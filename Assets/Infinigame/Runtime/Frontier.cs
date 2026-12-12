using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Infinigame.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Infinigame
{
    public class Frontier : MonoBehaviour
    {
        [NonSerialized] public Game game;
        public bool Collapsing => game.Fall.destroyed;
        public float Whiteout => Collapsing ? math.saturate((collapse - Moonfall.Consumption - Moonfall.Infall) / Moonfall.WhiteHole) : arrival;
        public string Ending => !game.Fall.active ? "" : Collapsing
            ? collapse < 1 ? "IMPACT · THE BURIED MIND IS COLLAPSING" : collapse < Moonfall.Consumption ? $"BLACK HOLE SYSTEM CONSUMPTION {math.ceil(Moonfall.Consumption - collapse):0}s" : collapse < Moonfall.Consumption + Moonfall.Infall ? $"BLACK HOLE · SHIP IN FREE FALL  {math.ceil(Moonfall.Consumption + Moonfall.Infall - collapse):0}s" : "WHITE HOLE · ATTEMPTING EXIT VECTOR"
            : game.System.Clock - game.Fall.began < Moonfall.Assembly ? "MOON ENGINES BUILT · SHIP FOLLOW LINK ACQUIRED"
            : game.System.Clock - game.Fall.began < Moonfall.Assembly + Moonfall.Ignition ? "IGNITION · MOON ENGINES FIRING"
            : $"{game.System.Descriptor.bodies[game.Fall.world].name.ToUpperInvariant()} SHIELD · IMPACT IN {math.ceil(game.Fall.began + game.Fall.duration - game.System.Clock):0}s";
        float Infall => math.saturate((collapse - Moonfall.Consumption) / Moonfall.Infall);
        bool falling;
        float3 shipOffset;
        float saved, deployed, collapse, arrival, transfer, kennelAssembly, berthAssembly;
        readonly List<Transform> plumes = new List<Transform>();
        int shownWorld = -1, shownRegion = -1, layout = -1;
        Task<SolarSystemDescriptor> next;
        Transform hole, impact, fireball, cloud, shockwave, debris, robotTemplate, shipTemplate;
        Transform planetaryShield;
        readonly List<(Transform mind, float size)> surfaceMinds = new List<(Transform, float)>();
        float shieldVisibility;
        Material membrane, neuralFolds;
        SolarSystemDescriptor worlds;
        readonly List<Transform> buildings = new List<Transform>();
        sealed class Unit
        {
            public Transform model, jets, pilot;
            public Unit carrier;
            public int landingWorld = -1, enemy = -1;
            public uint enemySeed;
            public bool landed, aboard, port, breakingAway;
            public float3 pad, foot;
            public float search, nextRally, nextLanding;
            public float3 rally;
            public MachineMotion motion;
            public LineRenderer beam;
            public bool ship, escort, pack, airborne;
            public Front front;
            public Colony colony;
            public float3 position, velocity, beamEnd;
            public float health = 70, age, fire;
        }
        [Serializable] public struct Ally { public bool ship; public float3 at; public Quaternion rotation; }
        readonly List<(bool ship, Transform model)> visitingUnits = new List<(bool, Transform)>();
        public float CollapseTime => collapse;
        public Ally[] VisibleAllies() => units.Where(u => u.model != null && u.model.gameObject.activeSelf).Select(u => new Ally { ship = u.ship, at = u.position, rotation = u.model.rotation }).ToArray();
        public void ShowParty(Ally[] allies, float time)
        {
            collapse = time;
            int count = allies?.Length ?? 0;
            for (int i = visitingUnits.Count - 1; i >= count; i--) { Destroy(visitingUnits[i].model.gameObject); visitingUnits.RemoveAt(i); }
            for (int i = 0; i < count; i++)
            {
                var ally = allies[i];
                if (i == visitingUnits.Count || ally.ship != visitingUnits[i].ship)
                {
                    var model = ally.ship ? Models.Ship() : Models.Robot();
                    model.SetParent(transform, false);
                    if (i == visitingUnits.Count) visitingUnits.Add((ally.ship, model));
                    else { Destroy(visitingUnits[i].model.gameObject); visitingUnits[i] = (ally.ship, model); }
                }
                visitingUnits[i].model.SetPositionAndRotation(ally.at - game.System.Anchor, ally.rotation);
            }
        }
        readonly List<Unit> units = new List<Unit>();
        Front PackFactory => Local.factory && Local.dogs >= 1 ? Local
            : game.Presence.fronts.Find(front => front.world == game.System.Reference && front.factory && front.dogs >= 1);
        bool UnfinishedBurrows => game.Stage >= Campaign.ThirdBurrow && game.Stage < Campaign.Citadel && game.Stage != Campaign.Recovery && game.Outpost.World == game.System.Reference && !game.Outpost.Fallen;
        public bool CanCallDogs => !game.HasCrewmate && !game.Player.flying && UnfinishedBurrows
            && (PackFactory != null || game.Escorts.order != EscortOrder.Patrol && units.Exists(unit => unit.escort && unit.health > 0));
        public void CallDogs()
        {
            if (!CanCallDogs) return;
            game.Escorts.pack = !game.Escorts.pack;
            game.Escorts.packWorld = game.System.Reference;
            kennelAssembly = berthAssembly = 0;
            game.Notify(game.Escorts.pack ? "ROBODOG ON THE WAY · GUARDS THE BURROW ENTRANCE" : "ROBODOG RETURNED TO PATROL");
            game.Write();
        }
        public string FleetHint => game.HasCrewmate ? "ESCORT ON STANDBY WHILE ANOTHER PILOT IS WITH YOU" : !game.Presence.fronts.Any(front => front.shipyard) ? "BUILD A SHIPYARD TO ASSEMBLE ESCORTS"
            : $"{units.Count(unit => unit.escort && unit.health > 0)}/1 SHIP ASSIGNED · " + (game.Escorts.order == EscortOrder.Follow ? "FOLLOW: stay beside you and defend against nearby ships, including during autopilot."
            : game.Escorts.order == EscortOrder.Attack ? "ATTACK: engage hostile ships within 2.5 km of you."
            : "PATROL: return to the shipyard and defend its orbit.");
        void Start() => game.System.ReferenceChanged += Rebase;
        void OnDestroy()
        {
            if (game?.System != null) game.System.ReferenceChanged -= Rebase;
            Destroy(membrane);
            Destroy(neuralFolds);
        }
        void Rebase(int from, int to)
        {
            foreach (var unit in units.Where(unit => unit.ship || unit.carrier != null))
            {
                if (unit.carrier?.landingWorld == from) unit.foot = unit.position;
                game.System.Descriptor.Rebase(from, to, game.System.Clock, ref unit.position, ref unit.velocity);
                unit.model.rotation = (Quaternion)game.System.Descriptor.Turn(from, to, game.System.Clock) * unit.model.rotation;
                unit.enemy = -1;
                unit.beam.enabled = false; unit.fire = 0;
            }
        }
        public Front Local => State(game.System.Reference);
        public int Region(int world, float3 position)
        {
            if (world != SolarSystemDescriptor.Home) return 0;
            int nearest = 0; float distance = float.MaxValue;
            float3 direction = math.normalizesafe(position);
            for (int region = 0; region < 3; region++)
            {
                float gap = math.distancesq(direction, Campaign.Site(game.System.Descriptor, Campaign.FirstBurrow + region));
                if (gap < distance) { nearest = region; distance = gap; }
            }
            return nearest;
        }
        public float Total(int world, System.Func<Front, float> count) => Enumerable.Range(0, world == SolarSystemDescriptor.Home ? 3 : 1).Sum(region => count(State(world, region)));
        public bool GroundControlled(int world) => Enumerable.Range(0, world == SolarSystemDescriptor.Home ? 3 : 1).All(region => War.Controlled(State(world, region)));
        public Front State(int world, int region = -1)
        {
            if (region < 0) region = world == game.System.Reference ? Region(world, game.Player.Position) : 0;
            foreach (var existing in game.Presence.fronts)
                if (existing.world == world && existing.region == region) return existing;
            int mission = Enumerable.Range(0, Campaign.Citadel + 1).FirstOrDefault(stage => Campaign.World(game.System.Descriptor, stage) == world);
            int rank = world == SolarSystemDescriptor.Home ? 0 : mission >= Campaign.Tower ? mission - Campaign.Tower + 1 : 8;
            var front = War.Create(world, game.Depth, rank);
            front.region = region;
            if (world == SolarSystemDescriptor.Home) front.aliens /= 3;
            if (game.System.Descriptor.bodies[world].kind != BodyKind.Rock) front.aliens = 0;
            game.Presence.fronts.Add(front);
            return front;
        }
        public void Settle()
        {
            bool rebuilt = worlds != game.System.Descriptor;
            if (rebuilt)
            {
                ShowParty(null, 0);
                worlds = game.System.Descriptor;
                deployed = collapse = 0; falling = false; next = null;
                if (hole != null) Destroy(hole.gameObject);
                if (impact != null) Destroy(impact.gameObject);
            }
            if (game.Fall.active && !game.Fall.destroyed && !worlds.bodies[game.Fall.moon].burnAttitude.HasValue)
            {
                var fall = game.Fall;
                var moon = worlds.bodies[fall.moon];
                Quaternion rotation = moon.Rotation(fall.began);
                Vector3 pole = game.EnginePole;
                Vector3 away = (float3)math.normalize(worlds.OrbitalPosition(fall.moon, fall.began) - worlds.OrbitalPosition(fall.world, fall.began));
                moon.burnAttitude = (quaternion)(Quaternion.FromToRotation(rotation * pole, away) * rotation);
            }
            if (game.Fall.ShieldUp(game.Depth, game.Stage))
            {
                var target = game.System.Bodies[game.Fall.world];
                if (planetaryShield == null || planetaryShield.parent != target.transform)
                {
                    if (planetaryShield != null) Destroy(planetaryShield.gameObject);
                    planetaryShield = new GameObject("Planetary shield").transform;
                    planetaryShield.SetParent(target.transform, false);
                    surfaceMinds.Clear();
                    shieldVisibility = -1;
                    var body = target.Descriptor;
                    float radius = Moonfall.ShieldRadius(body);
                    if (membrane == null) membrane = new Material(Resources.Load<Shader>("Shield")) { renderQueue = 3050 };
                    membrane.SetFloat("_PatternScale", 15f / radius);
                    Shapes.Part(planetaryShield, "Membrane", Shapes.Orb(1, 48), membrane, Vector3.zero, Vector3.one * radius, false);
                    if (neuralFolds == null) neuralFolds = Shapes.Material("Glow", new Color(0.86f, 0.25f, 0.61f));
                    var skin = new[] { game.Battle.MindTissue, neuralFolds };
                    var mesh = Resources.Load<Mesh>("Models/Surface mind");
                    const int count = 36;
                    for (int i = 0; i < count; i++)
                    {
                        // Spiral around the globe so every approach sees several rooted minds.
                        float y = 1 - 2 * (i + 0.5f) / count, angle = i * 2.399963f;
                        float ring = math.sqrt(1 - y * y);
                        Vector3 up = new Vector3(ring * math.cos(angle), y, ring * math.sin(angle));
                        float size = body.radius * (0.058f + 0.012f * math.sin(i * 1.7f));
                        var mind = Shapes.Part(planetaryShield, "Surface mind", mesh, skin[0],
                            up * body.GroundRadius(up), Vector3.one * size, false);
                        mind.transform.localRotation = Quaternion.FromToRotation(Vector3.up, up) * Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.up);
                        mind.GetComponent<MeshRenderer>().sharedMaterials = skin;
                        surfaceMinds.Add((mind.transform, size));
                    }
                }
            }
            else if (planetaryShield != null)
            {
                planetaryShield.gameObject.SetActive(false);
                Destroy(planetaryShield.gameObject);
                planetaryShield = null;
            }
            int signature = game.Colonies.Count * 4 + game.Presence.fronts.Count(front => front.shipyard) + ((game.Fall.armed || game.Fall.active) ? 1000 : 0);
            if (!rebuilt && layout == signature) return;
            layout = signature;
            foreach (var building in buildings) if (building != null) Destroy(building.gameObject);
            buildings.Clear(); plumes.Clear();
            if (rebuilt)
            {
                foreach (var unit in units) if (unit.model != null) Destroy(unit.model.gameObject);
                units.Clear(); shownWorld = -1;
            }
            foreach (var colony in game.Colonies)
            {
                var front = State(colony.world, colony.region);
                if (!front.factory) continue;
                if (rebuilt) game.System.Bodies[colony.world].Level(colony.site, front.shipyard ? 18 : 13);
                colony.site = math.normalizesafe(colony.site) * game.System.Descriptor.bodies[colony.world].GroundRadius(math.normalizesafe(colony.site));
                var foundations = game.System.Descriptor.bodies[colony.world].foundations;
                foundations.RemoveAll(item => math.distance(item.xyz, colony.site) < 2);
                foundations.Add(new float4(colony.site, front.shipyard ? 18 : 13));
                var model = Models.Building(front.shipyard ? Building.ShipFactory : Building.Factory);
                model.name = front.shipyard ? "Robodog shipyard" : "Robodog factory";
                model.SetParent(game.System.Bodies[colony.world].transform, false);
                model.localPosition = colony.site;
                model.localRotation = Quaternion.FromToRotation(Vector3.up, math.normalizesafe(colony.site));
                var defence = model.gameObject.AddComponent<FactoryDefence>(); defence.game = game; defence.world = colony.world;
                buildings.Add(model);
            }
            if ((game.Fall.armed || game.Fall.active) && !game.Fall.destroyed)
                for (int i = 0; i < 3; i++)
                {
                    var moon = game.System.Bodies[game.Fall.moon];
                    float angle = i * math.PI * 2 / 3;
                    float3 pole = game.EnginePole;
                    float3 side = math.normalizesafe(math.cross(pole, new float3(0, 1, 0)), new float3(1, 0, 0));
                    float3 up = math.normalize(pole + 0.55f * (side * math.cos(angle) + math.cross(pole, side) * math.sin(angle)));
                    var engine = Shapes.Part(moon.transform, "Moon engine", Models.Parts("Moon engine")[0], Shapes.Solid(Surface.Metal, new Color(0.6f, 0.7f, 0.75f)), up * moon.Descriptor.GroundRadius(up), Vector3.one * math.max(4, moon.Descriptor.radius * 0.025f)).transform;
                    engine.localRotation = Quaternion.FromToRotation(Vector3.up, up);
                    var plume = Shapes.Flame(engine, Vector3.up * 8.8f, Vector3.up, 20, 2.5f);
                    plume.gameObject.SetActive(false); plumes.Add(plume);
                    buildings.Add(engine);
                }
        }
        Front BuildFront
        {
            get
            {
                var site = game.Colonies.Find(colony => colony.world == game.System.Reference && math.distancesq(colony.site, game.Player.Position) < 30 * 30);
                return site != null ? State(site.world, site.region) : Local;
            }
        }
        bool JointSite(Front site) => game.Player.Has(Gear.Ship) && site.world != SolarSystemDescriptor.Home
            && (site.world == Campaign.World(game.System.Descriptor, Campaign.Tower) || game.Presence.fronts.Exists(front => front.shipyard));
        public string BuildLabel
        {
            get
            {
                var site = BuildFront;
                if (site.shipyard) return "Shipyard built";
                if (site.factory) return JointSite(site) ? "Upgrade to shipyard" : "Robodog factory built";
                return JointSite(site) ? "Build shipyard" : "Build robodog factory";
            }
        }
        public string Construction => game.Visiting ? "Only the host can build here" : CanBuild(2) ? "Build moon engines" : BuildLabel;
        public bool VisibleBuild(int choice) => choice == 0 || choice == 2 && game.Stage >= Campaign.Won;
        public bool CanBuild(int choice)
        {
            if (game.Player.flying || game.Player.Altitude >= 5 || game.System.ReferenceBody.kind != BodyKind.Rock) return false;
            if (choice == 2) return game.Stage == Campaign.Won && !game.Fall.armed && !game.Fall.active && game.System.ReferenceBody.orbit.parent > 0;
            if (game.System.ReferenceBody.Dry(game.Player.Position)) return false;
            var front = BuildFront;
            if (front.factory)
            {
                var existing = game.Colonies.Find(colony => colony.world == front.world && colony.region == front.region);
                return !front.shipyard && JointSite(front) && (existing == null || math.distancesq(existing.site, game.Player.Position) < 30 * 30);
            }
            return choice == 0 && game.FactoryUnlocked && (front.mindDead || front.kills >= War.RequiredKills(front));
        }
        public string FactoryHint(int choice)
        {
            if (game.Visiting) return "THE HOST CHOOSES WHERE TO BUILD";
            var front = BuildFront;
            return choice == 0 && JointSite(front) && front.factory && !front.shipyard && !CanBuild(0) ? "APPROACH THIS FACTORY TO ADD ITS SHIPYARD"
                : choice == 0 && JointSite(front) && (front.factory || CanBuild(0)) ? (front.shipyard ? "THIS FACTORY BUILDS ROBODOGS AND SHIPS" : front.factory ? "UPGRADE THIS REGIONAL FACTORY TO BUILD SHIPS HERE" : "BUILD HERE TO ASSEMBLE BOTH ROBODOGS AND SHIPS")
                : choice == 0 && front.factory ? "FACTORY BUILT · " + (front.mindDead ? game.Wording("factoryPack") : game.Wording("factoryMind"))
                : choice == 0 && !game.FactoryUnlocked ? game.Wording("factoryCore")
                : choice == 0 && (game.Player.flying || game.System.ReferenceBody.Dry(game.Player.Position) || game.Player.Altitude >= 5) ? game.Wording("factoryLand")
                : choice == 0 && front.mindDead ? $"REGION {front.region + 1} · READY TO BUILD · MIND SILENCED"
                : choice == 0 ? $"REGION {front.region + 1} · {(JointSite(front) ? "SHIPYARD" : "ROBODOG FACTORY")} · {front.kills}/{War.RequiredKills(front)} ALIENS DEFEATED\nReplicating laser robodogs hunt the remaining {math.ceil(front.aliens):0} bodies. A standing pack keeps new broods in check."
                : choice == 1 ? $"SHIPYARD UPGRADE · {(front.shipyard ? "BUILT" : !front.factory ? "BUILD A ROBODOG FACTORY FIRST" : !JointSite(front) ? "ESTABLISH YOUR FIRST SHIPYARD ON THE MOON" : "READY")}\n{game.Wording("factoryShips")}"
                : $"MOON ENGINES · {(game.Stage < Campaign.Won ? "DESTROY ALL CITADEL MINDS" : game.Fall.armed || game.Fall.active ? "ENGINES BUILT" : CanBuild(2) ? "READY HERE" : "LAND ANYWHERE ON ANY MOON")}\n{game.Wording("factoryMoon")}";
        }
        public void BuildFactory(int choice)
        {
            if (game.Visiting) { game.Notify("ONLY THE HOST CAN BUILD HERE"); return; }
            var front = BuildFront;
            if (choice == 2)
            {
                if (CanBuild(2))
                {
                    game.Fall.moon = game.System.Reference;
                    game.Fall.site = math.normalize(game.Player.Position);
                    game.Fall.armed = true;
                    Settle();
                    game.Hermit.Remark(game.Hermit.Briefing);
                    game.Write();
                }
                else game.Notify(FactoryHint(choice).Split('\n')[0]);
                return;
            }
            if (choice == 0 && front.factory && JointSite(front)) choice = 1;
            var body = game.System.ReferenceBody;
            if (body.kind != BodyKind.Rock) { game.Notify("A ROCKY WORLD IS REQUIRED"); return; }
            if (!CanBuild(choice) || !War.Build(front, choice == 1)) { game.Notify(FactoryHint(choice).Split('\n')[0]); return; }
            if (choice == 0) game.PartyObjective(Feat.FirstShift);
            if (front.world == SolarSystemDescriptor.Home && game.Presence.fronts.Count(f => f.world == front.world && f.factory) == 3)
                game.PartyObjective(Feat.HomeNetwork);
            if (!game.Colonies.Any(colony => colony.world == front.world && colony.region == front.region))
            {
                float3 ahead = math.normalizesafe(game.Player.Position + game.Player.walker.forward * 12);
                float3 site = ahead * body.GroundRadius(ahead);
                game.System.Bodies[front.world].Level(site, 13);
                site = ahead * body.GroundRadius(ahead);
                game.Colonies.Add(new Colony { world = front.world, region = front.region, site = site });
            }
            if (choice == 1 || JointSite(front) && War.Build(front, true))
            {
                choice = 1;
                game.Escorts.order = EscortOrder.Follow;
                var colony = game.Colonies.First(item => item.world == front.world && item.region == front.region);
                game.System.Bodies[front.world].Level(colony.site, 18);
                colony.site = math.normalizesafe(colony.site) * body.GroundRadius(math.normalizesafe(colony.site));
            }
            front.established = true;
            kennelAssembly = berthAssembly = deployed = 0;
            Settle();
            game.Hermit.Remark(choice == 1 ? game.Wording("shipyard") : game.Outpost.SiteCleared && game.Outpost.World == front.world
                && front.region == Region(front.world, game.Outpost.Position) ? game.Wording("factoryDelivery") : game.Wording(front.mindDead ? "factoryCleared" : "factory"));

            DrawUnits(0);
            game.GetComponent<ForearmConsole>()?.Home();
            game.Write();
        }
        public float LaunchAltitude => math.max(350, game.System.Descriptor.bodies[game.Fall.moon].radius * 0.85f);
        public void Launch()
        {
            game.Fall.began = game.System.Clock;
            game.Fall.duration = Moonfall.Assembly + Moonfall.Ignition + Moonfall.Transit;
            game.Player.flying = true;
            game.Fall.armed = false;
            game.Fall.active = true;
            Settle();
            game.Hermit.Remark(game.Hermit.Briefing);
            uint seed = game.Seed + 1;
            next = Task.Run(() => { var system = SolarSystemDescriptor.Beyond(seed); Campaign.Site(system, 0); return system; });
        }
        public float3 Target(float3 from, float3 player)
        {
            float nearest = math.distancesq(from, player);
            foreach (var unit in units)
                if (unit.health > 0 && math.distancesq(from, unit.position) < nearest)
                { player = unit.position; nearest = math.distancesq(from, player); }
            return player;
        }
        public bool Punch(float3 from, float3 step)
        {
            foreach (var unit in units)
                if (Combat.Crosses(from, step, unit.position + math.normalizesafe(unit.position), unit.ship ? 3 : 1.2f)) { game.Hermit.Punched(); return true; }
            return false;
        }
        public float3? FollowingDog
        {
            get
            {
                if (game.Escorts.pack && game.Escorts.packWorld == game.System.Reference && !game.Player.flying)
                    foreach (var unit in units) if (unit.pack && unit.health > 0) return unit.position;
                return null;
            }
        }
        public IEnumerable<(float3 position, bool ship)> Contacts => units.Where(unit => unit.health > 0).Select(unit => (unit.position, unit.ship));
        public void Collect(List<Scannable> things)
        {
            foreach (var unit in units) things.Add(new Scannable { name = unit.ship ? "Foundry autonomous combat ship" : "Foundry laser robodog", foot = unit.position, height = unit.ship ? 8 : 2, girth = unit.ship ? 10 : 1.2f });
            foreach (var colony in game.Colonies.Where(item => item.world == game.System.Reference))
                things.Add(new Scannable { name = "Foundry replication factory", foot = colony.site, height = 7, girth = 8 });
        }
        public void Tick()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            arrival = math.max(0, arrival - dt * 0.6f);
            if (game.Fall.armed && game.Player.flying && !game.Player.ship.landed
                && math.distance(game.Player.Position, game.System.ToReference(game.Fall.moon)) >= game.System.Descriptor.bodies[game.Fall.moon].radius + LaunchAltitude)
            {
                Launch();
                game.PartyObjective(Feat.EngineTest);
                game.Write();
            }
            if (Collapsing)
            {
                collapse += Time.unscaledDeltaTime;
                if (Infall > 0)
                {
                    float3 centre = game.System.ToReference(game.Fall.world);
                    if (!falling) { shipOffset = game.Player.ship.position - centre; falling = true; }
                    game.Player.ship.position = centre + shipOffset * (1 - Infall * Infall);
                    game.Player.ship.velocity = -shipOffset * (2 * Infall / Moonfall.Infall);
                    game.Player.ShowShipPosition();
                }
                if (next == null) { uint seed = game.Seed + 1; next = Task.Run(() => { var system = SolarSystemDescriptor.Beyond(seed); Campaign.Site(system, 0); return system; }); }
                if (collapse >= Moonfall.Consumption + Moonfall.Infall + Moonfall.WhiteHole && next.IsCompletedSuccessfully)
                {
                    game.PreparedSystem = next.Result; next = null;
                    game.PartyObjective(Feat.DifferentSky);
                    game.NextSystem(); collapse = 0; arrival = 1;
                    var body = game.System.ReferenceBody;
                    float3 up = math.normalizesafe(game.Player.Position);
                    game.Player.flying = true;
                    game.Player.ship.position = up * (body.radius * Shapes.AirTop(body) + 150);
                    game.Player.ship.velocity = float3.zero; game.Player.ship.landed = false;
                    game.Player.ship.rotation = quaternion.LookRotationSafe(-up, math.normalizesafe(Walker.Project(new float3(0, 1, 0), up), new float3(0, 0, 1)));
                    if (hole != null) Destroy(hole.gameObject);
                    if (impact != null) Destroy(impact.gameObject);
                }
                return;
            }
            if (game.Buried) return;
            game.Presence.Step(dt);
            for (int i = 0; i < game.System.Descriptor.bodies.Length; i++)
            {
                // Small moons join the simulation when first encountered.
                if (game.System.Descriptor.bodies[i].minorMoon) continue;
                if (i == SolarSystemDescriptor.Home)
                    for (int region = 0; region < 3; region++) State(i, region);
                var front = State(i);
                game.System.Descriptor.bodies[i].blight = game.System.Descriptor.bodies[i].SeaRadius > 0 ? math.saturate(front.aliens / 600) : 0;
            }
            foreach (var front in game.Presence.fronts) War.Step(front, dt, game.Pressure);
            // Only player-established factories send support. Recipients never relay it further.
            if ((transfer += dt) > 30)
            {
                transfer = 0;
                var planets = Enumerable.Range(1, game.System.Bodies.Length - 1).Where(i => game.System.Descriptor.bodies[i].orbit.parent == 0 && game.System.Descriptor.bodies[i].kind != BodyKind.Station).ToArray();
                foreach (var source in game.Presence.fronts.Where(front => front.established && front.shipyard && front.ships > 8).ToArray())
                {
                    int origin = Array.IndexOf(planets, game.System.Descriptor.Planet(source.world));
                    foreach (var target in game.Presence.fronts)
                    {
                        int destination = Array.IndexOf(planets, game.System.Descriptor.Planet(target.world));
                        if (origin < 0 || destination < 0 || target == source || !War.CanSpread(origin, destination) || target.alienShips <= 0) continue;
                        float count = math.min(2, source.ships * 0.05f);
                        source.ships -= count; target.ships += count;
                    }
                }
            }
            if (!game.Battle.quiet && game.Stage >= 2 && (deployed -= dt) <= 0)
            {
                var body = game.System.ReferenceBody;
                var front = Local;
                var factory = game.Colonies.FirstOrDefault(colony => colony.world == front.world && colony.region == front.region && math.distance(colony.site, game.Player.Position) < 700);
                deployed = (factory != null ? 3 : math.max(1.5f, 8 - game.Threat * 0.5f)) / game.Pressure;
                int patrols = game.Stage == Campaign.FirstBurrow && game.Challenge <= Difficulty.Normal ? 1 : factory != null ? 5 : math.min(40, 4 + game.Threat * 3);
                if (body.kind == BodyKind.Rock && front.aliens > 0 && game.Battle.Foes.Count(foe => foe.patrol) < patrols)
                {
                    var rnd = new Unity.Mathematics.Random((uint)(game.Presence.played * 100 + game.Seed) | 1);
                    float3 up = math.normalizesafe(factory?.site ?? game.Player.Position);
                    float3 direction = math.normalize(up + Walker.Project(rnd.NextFloat3Direction(), up) * ((factory == null ? rnd.NextFloat(70, 160) : rnd.NextFloat(25, 55)) / body.radius));
                    float3 ground = direction * (body.GroundRadius(direction) + Combat.SentryHeight);
                    if (!body.Dry(ground))
                    {
                        game.Battle.Add(FoeKind.Sentry, ground, game.Stage <= 2 ? MotileCaste.Stalker : (MotileCaste)rnd.NextInt(0, 3));
                        var foe = game.Battle.Foes[^1]; foe.patrol = true; game.Battle.Foes[^1] = foe;
                    }
                }
            }
            if (!game.Battle.quiet && game.Player.flying && Local.alienShips > 0 && units.Any(unit => unit.ship && math.distance(unit.position, game.Player.Position) < 2000)
                && game.Battle.Foes.Count(foe => foe.kind == FoeKind.Raider) < 3 && deployed > 0 && deployed <= dt)
            {
                float3 point = game.Player.Position - (float3)Camera.main.transform.forward * 1400 + math.normalizesafe(game.Player.Position) * 180;
                float3 up = math.normalizesafe(point);
                if (game.System.ReferenceBody.kind == BodyKind.Rock) point = up * math.max(math.length(point), game.System.ReferenceBody.radius * Shapes.AirTop(game.System.ReferenceBody) + 75);
                game.Battle.Add(FoeKind.Raider, point);
            }
            if (GroundControlled(game.System.Reference))
            {
                game.Battle.Foes.RemoveAll(foe => foe.kind != FoeKind.Mind && !foe.patrol && !foe.friendly && foe.kind != FoeKind.Raider && foe.kind != FoeKind.Base);
            }
            if (CanCallDogs && game.Escorts.packWorld != game.System.Reference)
            {
                game.Escorts.packWorld = game.System.Reference;
                game.Escorts.pack = true;
                kennelAssembly = 0;
            }
            DrawUnits(dt);
            FollowMoon();
            if (game.Fall.Finished(game.System.Clock))
            {
                game.Fall.destroyed = true;
                Settle();
                game.System.Bodies[game.Fall.moon].gameObject.SetActive(false);
                collapse = 0;
                game.Sounds.Nuke();
                game.Hermit.Remark(game.Wording("collapse"));
                game.Write();
            }
            if ((saved += dt) > 15) { saved = 0; game.Write(); }
        }
        public void FollowMoon()
        {
            if (game.Fall.active && !game.Fall.destroyed)
            {
                float3 moon = game.System.ToReference(game.Fall.moon);
                float radius = game.System.Descriptor.bodies[game.Fall.moon].radius;
                float3 planet = game.System.ToReference(game.Fall.world);
                float3 direction = math.normalizesafe(planet - moon, new float3(0, 0, 1));
                float3 above = math.normalizesafe(math.cross(direction, new float3(1, 0, 0)), new float3(0, 1, 0));
                // Watch the engines ignite from astern, then draw alongside to see both sides of the impact.
                float alongside = math.smoothstep(0.28f, 0.8f, (float)game.Fall.BurnFraction(game.System.Clock));
                var target = game.System.Descriptor.bodies[game.Fall.world];
                float clearance = math.lerp(180, math.max(180, Moonfall.ShieldRadius(target) - target.radius), alongside);
                game.Player.ship.position = moon - direction * (radius * math.lerp(4.5f, 1.1f, alongside) + clearance)
                    + math.cross(above, direction) * (radius * math.lerp(1.35f, 4.3f, alongside) + 60) + above * (radius * 0.5f + 30);
                float ignition = math.saturate((float)(game.System.Clock - game.Fall.began - Moonfall.Assembly) / Moonfall.Ignition);
                for (int i = 0; i < plumes.Count; i++)
                {
                    var plume = plumes[i];
                    plume.gameObject.SetActive(ignition > 0);
                    plume.localScale = new Vector3(2.5f, 10 * ignition, 2.5f);
                    plume.localPosition = Vector3.up * (8.8f + 10 * ignition);
                }
                game.Player.ship.velocity = (game.System.ToReference(game.Fall.moon, 0.1) - moon) * 10;
                float3 toMoon = math.normalizesafe(moon - game.Player.ship.position);
                float3 toPlanet = math.normalizesafe(planet - game.Player.ship.position);
                game.Player.ship.rotation = quaternion.LookRotationSafe(math.lerp(toMoon, toPlanet, 0.64f * alongside), above);
                game.Player.ship.landed = false;
            }
        }
        float3 PackRally(float3 dog)
        {
            var body = game.System.ReferenceBody;
            float3 at = game.Player.Position, up = math.normalizesafe(at);
            foreach (var burrow in body.burrows)
                if (burrow.Contains(at))
                {
                    up = math.normalizesafe(burrow.origin + math.rotate(burrow.rotation, new float3(3, 0, -36)));
                    return up * math.max(body.GroundRadius(up), body.SeaRadius + 2);
                }
            float3 course = Walker.Project(game.Player.Velocity, up);
            float3 behind = math.normalizesafe(Walker.Project(dog - at, up), -game.Player.walker.forward);
            if (math.lengthsq(course) > 1)
            {
                float3 heading = math.normalize(course);
                behind = math.normalizesafe(-heading + math.cross(up, heading) * 0.28f);
            }
            float height = math.max(0, math.length(at) - math.max(body.GroundRadius(up), body.SeaRadius));
            up = math.normalizesafe(at + behind * 15);
            float3 point = up * math.max(body.GroundRadius(up) + height, body.SeaRadius + 2);
            foreach (var burrow in body.burrows)
                if (burrow.Contains(point))
                {
                    up = math.normalizesafe(burrow.origin + math.rotate(burrow.rotation, new float3(3, 0, -36)));
                    return up * math.max(body.GroundRadius(up), body.SeaRadius + 2);
                }
            return point;
        }
        static void SeatPilot(Transform pilot, Transform ship)
        {
            pilot.SetParent(ship, false);
            pilot.name = "Robot pilot";
            pilot.localPosition = Models.PilotEye - new Vector3(0, 0.58f, 0.2f);
            pilot.localRotation = Quaternion.identity;
            pilot.localScale = Vector3.one * 0.55f;
        }

        static void BoardPilot(Unit dog)
        {
            Destroy(dog.jets.gameObject); Destroy(dog.beam.gameObject);
            SeatPilot(dog.model, dog.carrier.model);
            dog.motion.seated = true; dog.motion.speed = 0;
            dog.carrier.pilot = dog.model; dog.aboard = true;
        }

        float3 OutsideField(float3 at, float3 approach)
        {
            var field = game.Outpost.Shield;
            if (!field.active || game.Outpost.World != game.System.Reference || math.distancesq(at, field.centre) >= (field.radius + 3) * (field.radius + 3)) return at;
            float3 up = math.normalizesafe(field.centre);
            float3 side = math.normalizesafe(Walker.Project(approach - field.centre, up), game.Player.walker.forward);
            up = math.normalizesafe(field.centre + side * (field.radius + 5));
            return up * math.max(game.System.ReferenceBody.GroundRadius(up), game.System.ReferenceBody.SeaRadius + 1);
        }

        void DrawUnits(float dt)
        {
            var front = Local;
            Front yard = null, source = null;
            foreach (var site in game.Presence.fronts)
            {
                if (!site.shipyard || site.ships < 1) continue;
                source ??= site;
                if (site.world == front.world && (yard == null || site == front)) yard = site;
            }
            source = yard ?? source;
            bool solo = !game.HasCrewmate;
            bool onFoot = solo && !game.Player.flying && UnfinishedBurrows && game.Escorts.pack && game.Escorts.packWorld == front.world;
            var carrier = units.Find(unit => unit.escort && unit.health > 0);
            // Once a ship is assigned, its pilot is the ground companion as well.
            bool bringPilot = solo && source != null && game.Escorts.order != EscortOrder.Patrol;
            var packFactory = onFoot && !bringPilot ? PackFactory : null;
            int escorts = solo && source != null ? 1 : 0;
            int dogs = math.clamp((int)math.ceil(front.dogs) - (packFactory == front ? 1 : 0), 0, 7 - (onFoot ? 1 : 0));
            int ships = yard == null ? 0 : math.clamp((int)math.ceil(yard.ships) - (source == yard ? escorts : 0), 0, 3 - escorts);
            kennelAssembly -= dt;
            berthAssembly -= dt;
            if (shownWorld != game.System.Reference || shownRegion != front.region)
            {
                for (int i = units.Count - 1; i >= 0; i--)
                {
                    var unit = units[i];
                    if (unit.ship || unit.carrier != null || unit.pack && shownWorld == front.world) continue;
                    Destroy(unit.model.gameObject); units.RemoveAt(i);
                }
                shownWorld = game.System.Reference; shownRegion = front.region;
            }
            int dogCount = 0, shipCount = 0, packCount = 0, escortCount = 0;
            for (int i = 0; i < units.Count; i++)
            {
                var unit = units[i];
                bool keep = unit.health > 0 && (unit switch
                {
                    { escort: true } => escortCount < escorts,
                    { carrier: { } ship } => escorts > 0 && ship.health > 0,
                    { pack: true } => packFactory != null,
                    { ship: true } => unit.front == yard && shipCount < ships,
                    _ => dogCount < dogs
                });
                if (!keep) { Destroy(unit.model.gameObject); units.RemoveAt(i--); continue; }
                if (unit.pack) packCount++; else if (unit.escort) escortCount++; else if (unit.ship) shipCount++; else dogCount++;
            }
            bool disembark = bringPilot && onFoot && carrier != null && carrier.landed && carrier.landingWorld == front.world && carrier.pilot != null;
            // Keep assembly staggered, including escorts, and launch the actual AI model.
            for (int step = 0; step < 4; step++)
            {
                bool called = step == 0, escort = step == 1, ship = escort || step == 2;
                ref float assembly = ref (ship ? ref berthAssembly : ref kennelAssembly);
                if (assembly > 0 && !(called && disembark)) continue;
                if (called ? packCount > 0 || !disembark && packFactory == null : escort ? escortCount >= escorts : ship ? shipCount >= ships : dogCount >= dogs) continue;
                var origin = called ? disembark ? carrier.front : packFactory : escort ? source : ship ? yard : front;
                var colony = game.Colonies.FirstOrDefault(item => item.world == origin.world && item.region == origin.region);
                if (ship && colony != null && origin.world == game.System.Reference && game.Player.Has(Gear.Ship) && game.Player.ship.landed
                    && math.distancesq(colony.site, game.Player.ship.position) < 7 * 7) continue;
                if (ship && shipTemplate == null) { shipTemplate = Models.Ship(); shipTemplate.SetParent(transform, false); shipTemplate.gameObject.SetActive(false); }
                if (robotTemplate == null) { robotTemplate = Models.Robot(); robotTemplate.SetParent(transform, false); robotTemplate.gameObject.SetActive(false); }
                var model = called && disembark ? carrier.pilot : Instantiate(ship ? shipTemplate : robotTemplate);
                model.gameObject.SetActive(true);
                model.name = called ? "Robodog escort" : escort ? "Fleet escort" : ship ? "Robot patrol ship" : "Robodog patrol";
                MachineMotion motion = null;
                Transform pilot = null;
                if (!ship)
                {
                    if (called && disembark)
                    {
                        model.SetParent(null, true);
                        carrier.pilot = null;
                        motion = model.GetComponent<MachineMotion>(); motion.seated = false;
                    }
                    else motion = model.gameObject.AddComponent<MachineMotion>();
                    motion.quadruped = true;
                }
                else
                {
                    model.localScale = Vector3.one * 0.35f;
                    pilot = Instantiate(robotTemplate); pilot.gameObject.SetActive(true);
                    SeatPilot(pilot, model);
                    var seated = pilot.gameObject.AddComponent<MachineMotion>(); seated.quadruped = seated.seated = true;
                }
                var beam = new GameObject("Dorsal laser").AddComponent<LineRenderer>();
                beam.transform.SetParent(model, false); beam.positionCount = 2; beam.startWidth = beam.endWidth = ship ? 0.18f : 0.06f;
                beam.sharedMaterial = Shapes.Beam(new Color(0.2f, 2, 3)); beam.enabled = false;
                float3 position = colony?.site ?? game.Player.Position, velocity = float3.zero;
                if (colony != null && origin.shipyard && !ship)
                    position = Models.Kennel(colony.site);
                if (origin.world != game.System.Reference) game.System.Descriptor.Rebase(origin.world, game.System.Reference, game.System.Clock, ref position, ref velocity);
                if (called && disembark) position = (float3)model.position + game.System.Anchor;
                else if (called && colony == null) position = PackRally(game.Player.Position);
                bool fromFactory = colony != null && !(called && disembark);
                if (called && !disembark)
                    foreach (var burrow in game.System.ReferenceBody.burrows)
                        if (burrow.Contains(position))
                        {
                            float3 up = math.normalizesafe(burrow.origin + math.rotate(burrow.rotation, new float3(0, 0, -32)));
                            position = up * game.System.ReferenceBody.GroundRadius(up);
                            fromFactory = false;
                        }
                Transform jets = null;
                if (ship)
                {
                    jets = new GameObject("Patrol drive").transform;
                    jets.SetParent(model, false);
                    foreach (float side in new[] { -1f, 1f })
                        Shapes.Flame(jets, new Vector3(side * 1.3f, 0.02f, -3.44f), Vector3.back, 3.5f, 0.4f);
                }
                if (called)
                {
                    jets = new GameObject("Escort jetpack").transform;
                    jets.SetParent(model.Find("Torso"), false);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var nozzle = Shapes.Part(jets, "Lift engine", Models.Parts("Moon engine")[0], Shapes.Solid(Surface.Metal, Color.gray),
                            new Vector3(side * 0.37f, 0.13f, -0.23f), Vector3.one * 0.045f).transform;
                        nozzle.localRotation = Quaternion.Euler(160, 0, 0);
                        Shapes.Flame(nozzle, Vector3.up * 8.8f, Vector3.up, 17, 1.9f).gameObject.SetActive(false);
                    }
                }
                units.Add(new Unit { colony = colony, pilot = pilot, carrier = called && disembark ? carrier : null, jets = jets, pack = called, age = fromFactory ? 0 : 5, model = model, motion = motion, beam = beam, ship = ship, escort = escort, front = origin, health = ship || origin.mindDead ? 350 : 180, position = position });
                assembly = ship ? 3 : 3.5f;
            }
            foreach (var unit in units)
            {
                var colony = unit.colony;
                float3 home = colony?.site ?? unit.position, homeUp = math.normalizesafe(home), still = float3.zero;
                if (colony != null && unit.front.shipyard && !unit.ship)
                    home = Models.Kennel(colony.site);
                if (unit.front.world != game.System.Reference && (unit.age < 5 || !unit.pack && !(unit.escort && game.Escorts.order != EscortOrder.Patrol)))
                {
                    homeUp = math.rotate(game.System.Descriptor.Turn(unit.front.world, game.System.Reference, game.System.Clock), homeUp);
                    game.System.Descriptor.Rebase(unit.front.world, game.System.Reference, game.System.Clock, ref home, ref still);
                }
                unit.age += dt;
                if (unit.age < Effects.PrintTime)
                {
                    var pad = Quaternion.FromToRotation(Vector3.up, homeUp);
                    float height = Mathf.SmoothStep(unit.ship ? -1.15f : -1.85f, unit.ship ? 0.7f : 0.42f, unit.age / Effects.PrintTime);
                    unit.position = home + homeUp * height;
                    unit.model.SetPositionAndRotation(unit.position - game.System.Anchor, pad);
                    if (unit.ship) unit.jets.gameObject.SetActive(false);
                    if (unit.front.world == game.System.Reference)
                        game.Effects.PrintLayer(home + homeUp * (unit.ship ? 0.15f : 0.44f), pad, unit.age, dt, unit.ship ? 1.35f : 0.52f, unit.ship ? 1.25f : 0.85f);
                    continue;
                }
                bool following = unit.escort && game.Escorts.order != EscortOrder.Patrol;
                var body = game.System.ReferenceBody;
                bool returnPilot = unit.carrier != null && (!onFoot || !bringPilot || unit.carrier.landingWorld != front.world);
                if (unit.carrier != null && unit.carrier.landingWorld != front.world)
                {
                    // The pilot finishes walking to the berth in its own moon's moving frame.
                    unit.foot = Vector3.MoveTowards(unit.foot, unit.carrier.pad, 18 * dt);
                    unit.position = unit.foot;
                    float3 rest = default;
                    game.System.Descriptor.Rebase(unit.carrier.landingWorld, front.world, game.System.Clock, ref unit.position, ref rest);
                    unit.model.position = unit.position - game.System.Anchor;
                    if (math.distancesq(unit.foot, unit.carrier.pad) < 4) BoardPilot(unit);
                    continue;
                }
                if (unit.escort && unit.pilot != null && (!following || game.Player.flying && !game.Player.ship.landed))
                { unit.landingWorld = -1; unit.landed = false; }
                if (following && unit.landingWorld < 0 && (!game.Player.flying || game.Player.ship.landed)
                    && body.kind == BodyKind.Rock && math.distancesq(unit.position, game.Player.Position) < 450 * 450 && (unit.nextLanding -= dt) <= 0 && game.Player.Altitude < 20)
                {
                    unit.nextLanding = 1;
                    float3 upAtPlayer = math.normalizesafe(game.Player.Position);
                    float3 nearSide = math.normalizesafe(Walker.Project(unit.position - game.Player.Position, upAtPlayer), game.Player.walker.forward);
                    for (int i = 0; i < 8; i++)
                    {
                        float3 side = math.rotate(quaternion.AxisAngle(upAtPlayer, i * 2.4f), nearSide);
                        float3 spot = math.normalizesafe(game.Player.Position + side * (25 + i * 5));
                        float floor = body.GroundRadius(spot);
                        if (floor < body.SeaRadius || math.dot(spot, body.GroundNormal(spot)) < 0.84f) continue;
                        unit.pad = OutsideField(spot * floor, unit.position);
                        if (body.Dry(unit.pad) || math.distancesq(unit.pad, game.Player.ship.position) < 12 * 12) continue;
                        unit.landingWorld = front.world;
                        break;
                    }
                }
                bool landing = unit.escort && unit.landingWorld >= 0;

                float patrol = math.min(180, 12 + math.sqrt(unit.front.dogs) * 6);
                float3 target;
                if (following) target = game.Player.Position;
                else if (unit.ship)
                {
                    float angle = Time.time * 0.14f + units.IndexOf(unit) * 2.4f;
                    var world = game.System.Descriptor.bodies[unit.front.world];
                    float altitude = world.radius * (Shapes.AirTop(world) - 1) + 180;
                    float3 arc = (float3)(Quaternion.FromToRotation(Vector3.up, homeUp)
                        * new Vector3(math.cos(angle * 0.22f), 0, math.sin(angle * 0.22f)));
                    float3 centre = game.System.ToReference(unit.front.world);
                    target = centre + math.normalize(homeUp + arc * 0.16f) * (world.radius + altitude);
                }
                else if (unit.pack)
                {
                    if ((unit.nextRally -= dt) <= 0)
                    {
                        unit.rally = OutsideField(PackRally(unit.position), unit.position);
                        unit.nextRally = 0.15f;
                    }
                    target = returnPilot ? unit.carrier.position : unit.rally;
                }
                else
                {
                    // Leave through the open front and ease onto the patrol circle.
                    float arc = math.max(0, unit.age - 7) * 0.14f;
                    target = home + (float3)(Quaternion.FromToRotation(Vector3.up, homeUp) * new Vector3(math.sin(arc), 0, math.cos(arc))) * patrol;
                }
                bool docking = unit.ship && !following && unit.front.world == game.System.Reference && unit.age > 78;
                if (docking)
                {
                    float distance = math.length(Walker.Project(unit.position - home, homeUp));
                    target = home + homeUp * (distance > 5 ? 35 : 0.7f);
                }
                if (landing)
                {
                    target = unit.pad + math.normalizesafe(unit.pad) * 0.7f;
                    if (unit.landingWorld != front.world)
                    {
                        float3 rest = default;
                        game.System.Descriptor.Rebase(unit.landingWorld, front.world, game.System.Clock, ref target, ref rest);
                    }
                }
                var foes = game.Battle.Foes;
                bool hunting = !landing && !docking && !returnPilot && unit.age >= (unit.ship || unit.pack ? 5 : 7);
                if (hunting && (unit.search -= dt) <= 0)
                {
                    unit.search = 0.38f + 0.03f * (units.IndexOf(unit) % 5);
                    unit.enemy = -1;
                    float range = unit.pack ? 55 : unit.ship ? 2500 : patrol + 35;
                    float nearestSq = range * range;
                    float3 from = unit.position + math.normalizesafe(unit.position) * (unit.ship ? 0 : 1.4f);
                    for (int i = 0; i < foes.Count; i++)
                    {
                        var foe = foes[i];
                        float distance = math.distancesq(foe.position, unit.position);
                        if (distance >= nearestSq || foe.kind == FoeKind.Mind || foe.friendly || foe.health <= 0 || foe.protectedCore || (foe.kind == FoeKind.Raider) != unit.ship) continue;
                        if (!unit.ship && body.Dry(foe.position)) continue;
                        if (math.distance(foe.position, unit.pack ? target : following ? game.Player.Position : home) > (unit.pack ? 60 : unit.ship ? following && game.Escorts.order == EscortOrder.Follow ? 700 : 2500 : patrol + 35)) continue;
                        if (!game.Battle.ClearShot(from, foe.position)) continue;
                        unit.enemy = i; unit.enemySeed = foe.seed; nearestSq = distance;
                    }
                }
                int enemy = unit.enemy;
                if (!hunting || enemy < 0 || enemy >= foes.Count || foes[enemy].seed != unit.enemySeed || foes[enemy].health <= 0 || foes[enemy].protectedCore) enemy = -1;
                float3 aim = enemy >= 0 ? foes[enemy].position : target;
                float nearest = math.distance(unit.position, aim);
                if (enemy >= 0 && !unit.pack && (!following || game.Escorts.order == EscortOrder.Attack))
                {
                    unit.breakingAway = unit.ship && nearest < (unit.breakingAway ? 240 : 85);
                    target = unit.breakingAway ? unit.position + math.normalizesafe(unit.position - aim + math.cross(math.normalizesafe(unit.position), aim - unit.position) * 0.7f) * 240 : aim;
                }
                float3 before = unit.position;
                if (unit.pack)
                {
                    float gap = math.distance(before, target);
                    float3 normal = math.normalizesafe(before);
                    float ground = body.GroundRadius(normal);
                    float3 ahead = math.normalizesafe(before + math.normalizesafe(Walker.Project(target - before, normal)) * 6);
                    bool water = body.SeaRadius > 0 && math.min(ground, body.GroundRadius(ahead)) < body.SeaRadius + 0.4f;
                    bool catchingUp = gap > (unit.airborne ? 12 : 26);
                    unit.airborne = water || catchingUp || math.length(before) - ground > 0.55f || math.length(target) > body.GroundRadius(math.normalizesafe(target)) + 2;
                    if (catchingUp || water)
                    {
                        float3 direction = math.normalizesafe(target);
                        target = direction * math.max(math.length(target), math.max(body.GroundRadius(direction), body.SeaRadius) + 2);
                    }
                }
                if (unit.age < 5)
                {
                    float launch = unit.age - Effects.PrintTime;
                    unit.position = home + homeUp * (unit.ship ? 0.7f + launch * launch * 2.5f : math.lerp(0.42f, 0, math.saturate(launch - 2.5f)))
                        + (float3)(Quaternion.FromToRotation(Vector3.up, homeUp) * Vector3.forward) * (unit.ship ? launch * 0.8f : math.min(4.5f, launch * 1.6f));
                }
                else if (unit.ship)
                {
                    if (landing)
                    {
                        unit.position = unit.landed ? target : (float3)Vector3.MoveTowards(before, target, math.clamp(math.distance(before, target) * 0.7f, 4, 85) * dt);
                        unit.landed = math.distancesq(unit.position, target) < 0.01f;
                        unit.velocity = float3.zero;
                    }
                    else if (following)
                    {
                        unit.velocity = War.EscortVelocity(unit.velocity, target - before, enemy >= 0 && game.Escorts.order == EscortOrder.Attack ? foes[enemy].velocity : game.Player.Velocity, math.normalizesafe(before), unit.age, dt);
                        unit.position += unit.velocity * dt;
                    }
                    else if (enemy < 0 || nearest > 80)
                        unit.position = docking && math.distance(unit.position, home) < 45
                            ? Vector3.MoveTowards(unit.position, target, 8 * dt) : (Vector3)War.Follow(unit.position, target, following ? game.Player.Velocity : float3.zero, dt);
                    if (docking && math.distance(unit.position, home) < 1) unit.age = Effects.PrintTime;
                    float3 velocity = unit.position - before;
                    if (game.Outpost.Shield.Bounce(before, ref unit.position, ref velocity, 4)) unit.velocity = float3.zero;
                    if (game.Outpost.World == game.System.Reference && Combat.Crosses(before, unit.position - before, game.Outpost.Position, game.Stage == Campaign.Citadel ? 1500 : 120))
                        unit.position = game.Outpost.Resolve(before, unit.position, 3, out _);
                }
                else if (returnPilot && math.distancesq(before, unit.carrier.position) < 2.5f * 2.5f)
                {
                    BoardPilot(unit);
                    continue;
                }
                else if (unit.pack)
                {
                    if (unit.carrier != null) unit.model.localScale = Vector3.MoveTowards(unit.model.localScale, Vector3.one, dt * 2);
                    float3 delta = target - before;
                    float speed = math.min(unit.airborne ? math.max(35, math.length(game.Player.Velocity) + 10) : 9, math.max(0, math.length(delta) - 0.7f) * 1.5f);
                    unit.velocity = Walker.MoveTowards(unit.velocity, math.normalizesafe(delta) * speed, (unit.airborne ? 22 : 12) * dt);
                    unit.position = game.Outpost.Resolve(before, before + unit.velocity * dt, 0.55f, out _);
                }
                else if (enemy < 0 || nearest > 12)
                {
                    float3 step = Vector3.ClampMagnitude(Walker.Project(target - before, math.normalizesafe(before)), dt * 7);
                    unit.position = game.Outpost.Resolve(before, before + step, 0.7f, out _);
                }
                float3 up = math.normalizesafe(unit.position);
                if (unit.age >= 5 && body.kind == BodyKind.Rock && (!unit.ship || following || unit.front.world == game.System.Reference))
                {
                    float ground = body.GroundRadius(up);
                    if (unit.pack && ground < body.SeaRadius) unit.airborne = true;
                    float floor = unit.pack && unit.airborne ? math.max(ground, body.SeaRadius + 2) : unit.ship ? ground + (docking || landing ? 0.7f : 20) : ground;
                    if (!unit.ship && !unit.airborne || math.lengthsq(unit.position) < floor * floor) unit.position = up * floor;
                }
                if (!unit.ship)
                {
                    var shield = game.Outpost.Shield;
                    if (shield.Bounce(before, ref unit.position, ref unit.velocity, 0.8f)) unit.velocity = float3.zero;
                    unit.position = OutsideField(unit.position, before);
                }
                if (!unit.ship && body.Dry(unit.position)) { unit.position = before; unit.velocity = float3.zero; }
                if (unit.ship && unit.jets != null) unit.jets.gameObject.SetActive(math.distancesq(before, unit.position) > dt * dt);
                else if (unit.jets != null)
                    foreach (Transform nozzle in unit.jets) nozzle.GetChild(0).gameObject.SetActive(unit.airborne);
                float3 forward = math.normalizesafe(unit.ship ? aim - unit.position : Walker.Project(target - unit.position, up), math.cross(up, new float3(1, 0, 0)));
                if (!unit.ship && unit.age < 5) forward = Quaternion.FromToRotation(Vector3.up, homeUp) * Vector3.forward;
                if (unit.pack && unit.age >= 5)
                {
                    float3 bearing = Walker.Project(enemy >= 0 ? aim - unit.position : unit.velocity, up);
                    forward = math.normalizesafe(bearing, unit.model.forward);
                }
                if (unit.ship && unit.age >= 5)
                    forward = landing ? math.normalizesafe(Walker.Project(unit.model.forward, up), game.Player.walker.forward)
                        : math.normalizesafe(enemy >= 0 && !unit.breakingAway ? aim - unit.position : following ? unit.velocity : unit.position - before, unit.model.forward);
                Quaternion orientation = quaternion.LookRotationSafe(forward, up);
                if (unit.ship && unit.age < Effects.PrintTime + 1)
                    orientation = Quaternion.Slerp(Quaternion.FromToRotation(Vector3.up, homeUp), orientation, unit.age - Effects.PrintTime);
                unit.model.SetPositionAndRotation(unit.position - game.System.Anchor, unit.age >= 5 ? Quaternion.RotateTowards(unit.model.rotation, orientation, (unit.ship ? 95 : 180) * dt) : orientation);
                float3 travel = dt > 0 ? (unit.position - before) / dt : float3.zero;
                if (unit.motion != null)
                {
                    unit.motion.speed = math.length(Walker.Project(travel, up));
                    if (dt > 0 && unit.motion.LandedFoot) game.Sounds.Encounter(EncounterCue.Footfall, unit.position);
                }
                if (game.Hermit.Provoked && math.distance(unit.position, game.Player.Position) < 50 && game.Battle.ClearShot(unit.position + up, game.Player.Position + up))
                {
                    unit.beam.enabled = true; unit.beam.SetPosition(0, unit.position + up - game.System.Anchor);
                    unit.beam.SetPosition(1, game.Player.Position + up - game.System.Anchor);
                    game.Player.Hurt(100 * dt, "Destroyed by robot defensive fire after repeated attacks");
                    continue;
                }
                unit.fire -= dt;
                float3 emitter = unit.position + up * 1.4f;
                if (enemy >= 0 && nearest < (unit.ship ? 650 : 50) && unit.fire <= 0)
                {
                    unit.fire = unit.ship ? 0.36f : 0.3f;
                    if (unit.ship)
                    {
                        Vector3 port = Models.WingPort;
                        if (unit.port) port.x = -port.x;
                        emitter = (float3)unit.model.TransformPoint(port) + game.System.Anchor;
                        var gun = Combat.Guns[0];
                        float3 intercept = Combat.Intercept(aim - emitter, foes[enemy].velocity - travel, gun.speed);
                        if (math.dot(unit.model.forward, intercept) > 0.9f && game.Battle.ClearShot(emitter, aim))
                        {
                            game.Battle.FriendlyFire(emitter, emitter + intercept * nearest, gun, following, travel);
                            game.Sounds.Shot(gun.voice, 0.4f * math.saturate(1 - math.distance(emitter, game.Player.Position) / 900));
                            unit.port = !unit.port;
                        }
                    }
                    else
                    {
                        var gun = Combat.Arms[1]; gun.damage = unit.fire * (unit.front.mindDead ? 64 : 28);
                        if (game.Outpost.Visible(emitter, aim) && !game.Outpost.Shield.Blocks(emitter, aim - emitter, out _))
                        {
                            unit.beamEnd = game.Battle.FriendlyFire(emitter, aim, gun);
                            unit.motion.recoil = 1;
                            game.Sounds.Encounter(EncounterCue.Emitter, emitter);
                        }
                        else unit.enemy = enemy = -1;
                    }
                }
                unit.beam.enabled = !unit.ship && enemy >= 0 && unit.fire > 0.20f && math.lengthsq(unit.beamEnd) > 0;
                if (unit.beam.enabled)
                {
                    unit.beam.SetPosition(0, emitter - game.System.Anchor);
                    unit.beam.SetPosition(1, unit.beamEnd - game.System.Anchor);
                }
                for (int i = game.Battle.Bolts.Count - 1; i >= 0; i--)
                {
                    var bolt = game.Battle.Bolts[i];
                    if (!bolt.hostile || !Combat.Crosses(bolt.position, bolt.velocity * dt, unit.position + up, unit.ship ? 8 : 1.4f)) continue;
                    unit.health -= bolt.damage * (unit.front.mindDead ? 0.15f : unit.ship ? 1 : 0.65f); game.Battle.Bolts.RemoveAt(i);
                }
                unit.health -= body.LavaDamage(unit.position, unit.ship ? Ship.Clearance : 0.7f, Time.time) * dt;
                if (unit.health <= 0)
                {
                    if (unit.carrier != null) unit.carrier.health = 0;
                    if (unit.ship) unit.front.ships = math.max(0, unit.front.ships - 1); else unit.front.dogs = math.max(0, unit.front.dogs - 1);
                    game.Corpses.AddModel(unit.model, unit.position, travel, unit.ship);
                    unit.model.gameObject.SetActive(false);
                }
            }
            units.RemoveAll(unit => unit.aboard);
        }
        void LateUpdate()
        {
            if (planetaryShield != null)
            {
                // Reveal the minds and membrane together, reaching full size at Triton's orbit.
                float distance = Vector3.Distance(Camera.main.transform.position, planetaryShield.position);
                float visibility = game.Depth == 1 ? 1 - math.smoothstep(4.5f, 9f, distance / worlds.bodies[game.Fall.world].radius) : 1;
                if (shieldVisibility != visibility)
                {
                    shieldVisibility = visibility;
                    planetaryShield.gameObject.SetActive(visibility > 0);
                    membrane.SetFloat("_Visibility", visibility);
                    foreach (var (mind, size) in surfaceMinds) mind.localScale = Vector3.one * (size * visibility);
                }
            }
            if (!Collapsing) return;
            var system = game.System;
            float3 centre = system.ToReference(game.Fall.world) - system.Anchor;
            if (hole == null)
            {
                hole = Shapes.Part(transform, "Singularity", Shapes.Orb(1, 48), Shapes.Material("Glow", Color.black), Vector3.zero, Vector3.one).transform;
                Shapes.Part(hole, "Accretion disc", Models.Parts("Accretion")[0], new Material(Resources.Load<Shader>("Accretion")), Vector3.zero, Vector3.one, false);
                var lens = Shapes.Part(hole, "Lensed light", Models.Parts("Light ring")[0], new Material(Resources.Load<Shader>("Accretion")), Vector3.zero, Vector3.one, false);
                lens.transform.localRotation = Quaternion.Euler(74, 0, 0);
            }
            hole.position = centre;
            hole.gameObject.SetActive(Whiteout < 0.75f);
            float radius = 300 + collapse * 45;
            hole.localScale = Vector3.one * radius * math.saturate(collapse / 3);
            if (impact == null)
            {
                impact = new GameObject("Moon impact").transform;
                impact.SetParent(transform, false);
                fireball = Shapes.Part(impact, "Flash", Shapes.Orb(1, 48), Shapes.Material("Glow", Color.white), Vector3.zero, Vector3.one, false).transform;
                cloud = new GameObject("Rising fire cloud").transform;
                cloud.SetParent(impact, false);
                var plumeMesh = Shapes.Rock(12);
                var embers = Shapes.Hull(new Color(0.95f, 0.46f, 0.10f), 24, new Color(0.42f, 0.09f, 0.012f));
                Shapes.Part(cloud, "Column", plumeMesh, embers, Vector3.up * 0.7f, new Vector3(0.85f, 2.3f, 0.85f), false);
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * math.PI / 6;
                    Shapes.Part(cloud, "Billow", plumeMesh, embers, new Vector3(math.cos(angle) * 0.65f, 1.35f + 0.08f * math.cos(3 * angle), math.sin(angle) * 0.65f),
                        new Vector3(1.6f, 1.05f, 1.6f), false);
                }
                shockwave = Shapes.Part(impact, "Shock front", Models.Parts("Shock front")[0], Shapes.Material("Glow", new Color(1, 0.66f, 0.21f)), Vector3.zero, Vector3.one, false).transform;
                debris = new GameObject("Impact ejecta").transform;
                debris.SetParent(impact, false);
                var rock = Shapes.Rock(3);
                var crust = Shapes.Hull(new Color(0.23f, 0.1f, 0.06f), 1, new Color(0.8f, 0.19f, 0.025f));
                var scatter = new Unity.Mathematics.Random(731);
                for (int i = 0; i < 96; i++)
                {
                    var chunk = Shapes.Part(debris, "Fragment", rock, crust, scatter.NextFloat3Direction() * scatter.NextFloat(0.5f, 1),
                        scatter.NextFloat3(0.018f, 0.075f), false);
                    chunk.transform.localRotation = scatter.NextQuaternionRotation();
                }
            }
            float infall = Infall;
            bool whiteHole = infall >= 1;
            float3 outward = math.normalizesafe(system.ToReference(game.Fall.moon) - system.ToReference(game.Fall.world), new float3(0, 1, 0));
            impact.position = whiteHole ? centre : centre + outward * system.Descriptor.bodies[game.Fall.world].radius;
            impact.up = outward;
            float burst = math.saturate(collapse / 3);
            fireball.localScale = Vector3.one * radius * (whiteHole ? Whiteout * 14 : (1 - burst) * math.exp(-4 * burst) * (0.7f + 6 * math.sqrt(burst)));
            fireball.GetComponent<MeshRenderer>().sharedMaterial.color = whiteHole ? Color.white : Color.Lerp(Color.white, new Color(1, 0.22f, 0.035f), burst);
            float plume = math.smoothstep(0, 0.55f, burst) * (1 - math.smoothstep(2.5f, 4, collapse));
            cloud.localScale = Vector3.one * (radius * 1.45f * plume);
            cloud.localPosition = Vector3.up * (radius * burst);
            cloud.gameObject.SetActive(plume > 0);
            shockwave.gameObject.SetActive(burst < 1);
            shockwave.localScale = Vector3.one * radius * (0.7f + 5 * burst);
            debris.gameObject.SetActive(collapse < 7);
            debris.localScale = Vector3.one * radius * (0.7f + 8 * math.sqrt(math.saturate(collapse / 7)));
            float overview = math.smoothstep(1, 3, collapse);
            for (int i = 0; i < system.Bodies.Length; i++)
            {
                var body = system.Bodies[i];
                // At zero scale every camera would appear to be at the centre of every moon.
                if (collapse >= Moonfall.Consumption || i == game.Fall.moon || i == game.Fall.world)
                {
                    body.gameObject.SetActive(i == game.Fall.world && collapse < 0.75f);
                    continue;
                }
                if (overview == 0) continue;
                float delay = i == 0 ? 4 : math.min(5, 1 + i * 0.1f);
                float t = math.saturate((collapse - delay) / (Moonfall.Consumption - delay));
                float3 offset = system.ToReference(i) - system.Anchor - centre;
                // Compress astronomical distances for the visor's final system-wide view.
                float3 orbit = math.normalizesafe(offset, new float3(0, 0, 1)) * radius * (4.5f + i % 7 * 0.45f);
                body.transform.position = centre + math.lerp(offset, math.rotate(quaternion.RotateY(t * t * 5), orbit) * (1 - t * t), overview);
                var parent = body.Descriptor.orbit.parent > 0 ? system.Descriptor.bodies[body.Descriptor.orbit.parent] : body.Descriptor;
                float scale = i == 0 ? 0.8f / body.Descriptor.radius : (parent.kind == BodyKind.Gas ? 0.4f : 0.18f) / parent.radius;
                body.transform.localScale = Vector3.one * math.lerp(1, radius * scale * (1 - t * t), overview);
            }
        }
    }
}
