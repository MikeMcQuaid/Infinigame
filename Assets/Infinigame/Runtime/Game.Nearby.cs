using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Infinigame.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Infinigame
{
    public partial class Game
    {
        const string Nearby = "Multiplayer", AddressPage = "Join by address", NamePage = "Player name", PartyDifficulty = "Expedition difficulty";
        public const int Protocol = 6;
        public const int Generator = 6;
        [Serializable] public class Pilot
        {
            static readonly string[] symbols = { "◆", "●", "▲", "■" };
            public string name;
            public List<Perk> perks = new List<Perk>();
            public int seat, world, damageRank, rateRank, weapon, hand, missionReset, mends;
            public Difficulty difficulty;
            public float3 at, velocity, shipAt;
            public quaternion shipRotation;
            public bool hasShip, shipLanded, buried;
            public int dug;
            public quaternion rotation;
            public TrackedSuit suit;
            public bool flying, idle;
            public float health, hull, energy, strike, pitch, waist;
            public string Label => symbols[seat] + " " + name;
            public bool Valid(int worlds) => !string.IsNullOrEmpty(name) && name.Length <= 24 && world >= 0 && world < worlds
                && (perks == null || perks.Count <= Progression.Slots && perks.Distinct().Count() == perks.Count)
                && (suit == null || suit.Valid) && (uint)difficulty <= (int)Difficulty.Realistic && math.all(math.isfinite(at)) && math.lengthsq(at) < 1e24f
                && (!hasShip || math.all(math.isfinite(shipAt)) && math.lengthsq(shipAt) < 1e24f && math.abs(math.length(shipRotation.value) - 1) < 0.05f)
                && math.all(math.isfinite(velocity)) && math.all(math.isfinite(rotation.value)) && math.abs(math.length(rotation.value) - 1) < 0.05f;
        }
        [Serializable] class Hello { public int protocol, generator; public string id, name; public Difficulty difficulty; }
        [Serializable] class Recovery
        {
            public bool buried;
            public int hands, phase;
            public float elapsed;
        }
        Recovery Opening => Stage <= Campaign.Stranger || Buried || dugHands != 0 ? new Recovery {
            buried = Buried, hands = dugHands, phase = Tutorial.Phase, elapsed = Tutorial.Elapsed } : null;

        void ApplyRecovery(Recovery state)
        {
            if (state == null) return;
            if (!guest && burial != null)
            {
                if (dugHands != state.hands) OpenRubble(state.hands);
                if (!state.buried) LeaveHole();
            }
            if (Stage == Campaign.Stranger) Tutorial.Synchronise(state.phase, state.elapsed);
        }

        [Serializable] class Shared
        {
            public uint seed;
            public int stage, kit, depth, left;
            public bool cheated, gate, invulnerable, shortEarthRoute, longEarthRoute, legacyRoute;
            public int missionReset, mends, refits;
            public double clock;
            public Moonfall fall;
            public Presence presence;
            public List<Colony> colonies;
            public List<Ruin> ruins;
            public Pilot host, returning;
            public Recovery recovery;
            public float3 hole, homeBerth, robot, robotFacing;
            public string expedition;
        }
        [Serializable] class PartyCheckpoint
        {
            public Pilot host;
            public Recovery recovery;
            public ShipState ship;
            public uint seed;
            public int stage, left;
            public float health, hull, energy, escape;
            public bool guarded;
            public int[] doors;
            public List<SavedArea> areas = new List<SavedArea>();
        }
        [Serializable] class SavedArea
        {
            public int world;
            public Foe[] foes;
            public Bolt[] bolts;
            public Blast[] marks;
        }
        PartyCheckpoint SavedParty => !guest && save.party?.host != null && save.party.seed == Seed && save.party.stage == Stage ? save.party : null;
        void SaveCheckpoint()
        {
            var record = new PartyCheckpoint { seed = Seed, stage = Stage, recovery = Opening, host = LocalPilot(), ship = Player.ship, left = Outpost.Left,
                health = Player.health, hull = Player.hull, energy = Player.energy, escape = Outpost.Escape,
                guarded = Outpost.GuardsPlaced, doors = Outpost.BrokenWalls() };
            save.clock = System.Clock;
            for (int i = 0; i < System.Bodies.Length; i++)
            {
                var marks = System.Descriptor.bodies[i].blasts;
                if (i != System.Reference && marks.Length == 0 && !away.ContainsKey(i)) continue;
                var area = i == System.Reference ? EncounterAt(i) : away.TryGetValue(i, out var stored) ? stored : null;
                record.areas.Add(new SavedArea { world = i, marks = marks, foes = area?.foes.ToArray(), bolts = area?.bolts.ToArray() });
            }
            save.party = record;
        }
        void RestoreCheckpoint()
        {
            var record = SavedParty;
            if (!record.host.Valid(System.Bodies.Length)) return;
            Arrive(record.host, true);
            Player.ship = record.ship;
            Player.health = record.health; Player.hull = record.hull; Player.energy = record.energy;
            foreach (var area in record.areas)
            {
                if ((uint)area.world >= System.Bodies.Length) continue;
                System.Bodies[area.world].RestoreGround(area.marks);
                var battle = EncounterAt(area.world);
                battle.foes.Clear(); battle.bolts.Clear();
                if (area.foes != null) battle.foes.AddRange(area.foes);
                if (area.bolts != null) battle.bolts.AddRange(area.bolts);
            }
            if (record.recovery?.buried == true)
            {
                float3 up = math.normalize(Player.walker.position);
                System.Bodies[System.Reference].DigRecoveryHole(up);
                Player.walker.position = up * System.ReferenceBody.GroundRadius(up);
                if (burial == null) { rebuildingUnderground = true; CoverHole(); }
            }
            if (burial != null) { burial.localPosition = Player.walker.position; burial.localRotation = Quaternion.LookRotation(Player.walker.forward, math.normalize(Player.Position)); }
            ApplyRecovery(record.recovery);
            Outpost.ApplyParty(record.left, record.escape, record.doors, record.guarded);
        }
        [Serializable] class Frame
        {
            public double clock;
            public bool paused;
            public Recovery recovery;
            public Pilot[] pilots;
            public int world, stage, left;
            public float escape, collapse;
            public Frontier.Ally[] allies;
            public Foe[] foes;
            public Bolt[] bolts;
            public int[] doors;
        }
        [Serializable] public class GuestBook
        {
            public string id;
            public Achievements credit = new Achievements();
            public int experience, helpedStage = -1, stage;
            public uint seed;
            public Pilot last;
            public int berth;
            public float3 homeBerth;
            public uint berthSeed;
        }
        [Serializable] class TerrainFrame { public int world; public Blast[] marks; }
        [Serializable] class Shot { public int world, slot; public float3 from, aim; }
        readonly NearbyLink link = new NearbyLink();
        NearbyDiscovery discovery;
        readonly Pilot[] pilots = new Pilot[NearbyLink.Places];
        readonly GuestBook[] crewBooks = new GuestBook[NearbyLink.Places];
        readonly float[] lastContact = new float[NearbyLink.Places];
        readonly Transform[] figures = new Transform[NearbyLink.Places];
        readonly Transform[] parkedShips = new Transform[NearbyLink.Places];
        public Transform HostFigure => figures[0];
        public string PilotName => localName;
        readonly bool[] shipFigures = new bool[NearbyLink.Places];
        readonly Dictionary<int, Blast[]> sentTerrain = new Dictionary<int, Blast[]>();
        readonly Dictionary<int, Blast[]> incomingTerrain = new Dictionary<int, Blast[]>();
        bool wired, joining, guest, interrupted, hostPaused, worldDirty;
        double confirmedClock;
        string status, address = "", draft, localName, guestId, nameParent;
        bool selectText;
        bool HasPilotName => !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(Prefs + ".playerName"));
        public bool EditingPilot => Page == NamePage || Page == AddressPage;
        public bool NearbyPage => EditingPilot || Page == Nearby || Page == PartyDifficulty;
        Difficulty guestLevel;
        float nextFrame, nextShot, lastHost, nextCheckpoint;
        int receivedExperience;
        string progressKey;
        Frame latest;
        Shared arriving, latestShared, pendingSystem;
        int advertised = -1;
        public bool Visiting => guest;
        public bool InParty => link.Hosting || guest;
        public bool HasCrewmate => guest || Array.Exists(crewBooks, book => book != null);
        public bool WaitingForHost => guest && (hostPaused || !link.Connected);
        public IEnumerable<Pilot> Teammates => pilots.Where(p => p != null && p.seat != link.Seat);
        public string PartyStatus => WaitingForHost ? link.Connected ? "WAITING FOR HOST" : "HOST DISCONNECTED · LEAVE VIA MENU" : null;
        bool SimPaused => interrupted || Paused || Dead || mapOpen || ShowControls || Hermit.Talking || !Ready;
        public Vector3 ScenePosition(Pilot p, bool ship = false)
        {
            var d = System.Descriptor;
            float3 at = ship ? p.shipAt : p.at;
            float3 point = p.world == System.Reference ? at : d.ToLocal(System.Reference, System.Clock, d.ToInertial(p.world, System.Clock, at));
            return point - System.Anchor;
        }
        Pilot LocalPilot() => new Pilot {
            missionReset = save.missionReset, mends = save.mends,
            hasShip = Player.ShipOverhead || Player.Has(Gear.Ship) && !Player.ShipLost, shipAt = Player.ship.position, shipRotation = Player.ship.rotation, shipLanded = Player.ship.landed, buried = Buried, dug = dugHands,
            name = localName ?? save.party?.host?.name, seat = math.max(0, link.Seat), world = System.Reference, at = Player.Position, velocity = Player.Velocity,
            suit = DeviceControls.VR && !Player.flying ? GetComponent<Arms>().CaptureSuit() : null,
            weapon = Player.Arm, hand = Player.PunchHand, strike = Player.BodyMotion.strike, pitch = Player.BodyMotion.aimPitch, waist = Player.BodyMotion.waistYaw,
            perks = Progression.perks, flying = Player.flying, idle = SimPaused, health = Player.health, hull = Player.hull, energy = Player.energy, difficulty = Challenge, damageRank = Progression.ranks[(int)Upgrade.Damage], rateRank = Progression.ranks[(int)Upgrade.FireRate], rotation = Player.flying ? Player.ship.rotation :
                quaternion.LookRotationSafe(Player.walker.forward, math.normalizesafe(Player.Position, math.up()))
        };
        Shared WorldState(int seat)
        {
            var book = crewBooks[seat];
            float3 hole = Buried ? GuestHole(book.berth) : default;
            if (Buried && System.Reference == SolarSystemDescriptor.Home) book.homeBerth = hole;
            else if (book.berthSeed != Seed || !math.any(book.homeBerth != 0))
            {
                var centre = Campaign.Site(System.Descriptor, 0);
                var forward = math.normalizesafe(math.cross(centre, new float3(0.2f, 0.9f, 0.4f)));
                float3 side = math.cross(centre, forward);
                book.homeBerth = centre * System.Descriptor.bodies[SolarSystemDescriptor.Home].GroundRadius(centre) + 24 * (book.berth == 3 ? -forward : book.berth == 1 ? side : -side);
            }
            book.berthSeed = Seed;
            return new Shared { hole = hole, homeBerth = book.homeBerth, robot = Hermit.Position, robotFacing = Hermit.Facing,
                expedition = save.partyId, legacyRoute = save.legacyRoute, shortEarthRoute = save.shortEarthRoute, longEarthRoute = save.longEarthRoute, recovery = Opening, seed = Seed, depth = Depth, stage = Stage, kit = save.kit, clock = System.Clock, gate = save.gate,
                invulnerable = GodMode, missionReset = save.missionReset, mends = save.mends, refits = save.refits,
                cheated = save.usedCheats || GodMode, fall = Fall, presence = Presence, colonies = Colonies, ruins = Ruins, host = LocalPilot(), left = Outpost.Left };
        }

        string[] NearbyItems()
        {
            if (EditingPilot) return new[] { draft ?? "",
                Page == NamePage ? "Save" : "Continue", "Back" };
            if (Page == PartyDifficulty) return Enum.GetNames(typeof(Difficulty)).Append("Back").ToArray();
            if (guest) return new[] { "Leave expedition", "Back" };
            if (link.Hosting) return new[] { "Stop hosting", "Back" };
            if (!Title) return new[] { "Start hosting", NamePage, "Back" };
            if (joining) return new[] { "Cancel connection" };
            return new[] { AddressPage }.Concat(discovery?.Offers.Select(o => o.name) ?? Enumerable.Empty<string>()).Append("Back").ToArray();
        }
        string NearbyHint => EditingPilot && status != null ? status : Page == AddressPage ? "Enter the local IPv4 address shown in the host’s Multiplayer menu."
            : Page == NamePage && !DeviceControls.Touch && !DeviceControls.VR ? "Type in the highlighted field. Press Return or choose Save."
            : Page == NamePage ? "This name appears beside your suit and ship. You can change it in Settings."
            : Page == PartyDifficulty ? $"Joining {address}. Choose how much damage you deal and receive."
            : status ?? discovery?.Error ?? (link.Hosting ? $"Open · {1 + link.Count}/4 · {string.Join(" / ", NearbyDiscovery.Addresses().Select(a => a.ToString()))}"
            : guest ? $"Your difficulty · {Challenge}. The host controls construction and saves this expedition."
            : !Title ? $"Host as {localName} and allow up to three players on your local network to join."
            : "Use the same local network. Allow local network access on Apple devices or private network access in Windows Firewall.");
        void SetupLink()
        {
            if (wired) return;
            wired = true;
            string key = Prefs + ".nearbyPilot";
            guestId = PlayerPrefs.GetString(key, "");
            if (!Guid.TryParseExact(guestId, "N", out _)) { guestId = Guid.NewGuid().ToString("N"); PlayerPrefs.SetString(key, guestId); }
            localName = PlayerPrefs.GetString(Prefs + ".playerName", "Explorer " + guestId.Substring(0, 4));
            guestLevel = (Difficulty)math.clamp(PlayerPrefs.GetInt(Prefs + ".nearbyDifficulty", (int)Difficulty.Normal), 0, (int)Difficulty.Realistic);
            link.Message += Receive;
            link.Accepted += seat => { batteries[seat] = Suit.Capacity; chargedAt[seat] = Time.time; sweepUntil[seat] = 0; lastContact[seat] = Time.unscaledTime; for (int w = 0; w < recoveries.GetLength(1); w++) recoveries[seat, w] = 0; };
            link.Left += seat => { pilots[seat] = null; crewBooks[seat] = null; lastContact[seat] = -1; };
        }
        void Discover(bool hosting = false)
        {
            discovery?.Dispose();
            // A DNS-SD instance label has 63 UTF-8 bytes, including the crew count.
            string label = localName.Replace('.', '·');
            while (global::System.Text.Encoding.UTF8.GetByteCount(label) > 54) label = label.Substring(0, label.Length - 1);
            discovery = new NearbyDiscovery(hosting ? $"{label} · {1 + link.Count}/4" : null);
            advertised = link.Count;
        }
        void OpenNearby()
        {
            if (Title || !Ready || guest || link.Hosting || !HasPilotName) return;
            try { link.Open(); if (string.IsNullOrEmpty(save.partyId)) save.partyId = Guid.NewGuid().ToString("N"); nextCheckpoint = Time.unscaledTime + 15; worldDirty = true; status = null; Discover(true); }
            catch (SocketException e) { status = "Could not open expedition · " + e.SocketErrorCode; }
        }
        public void JoinNearby(string host, Difficulty difficulty)
        {
            if (!Title || joining || guest) return;
            SetupLink();
            if (!ValidAddress(host, out var ip))
            { status = "Enter a valid IPv4 address."; return; }
            discovery?.Dispose(); discovery = null;
            guestLevel = difficulty;
            try { link.Join(ip.ToString()); joining = true; status = "Connecting to " + ip; Page = Nearby; Selected = 0; }
            catch (SocketException e) { status = "Could not connect · " + e.SocketErrorCode; }
        }
        static bool ValidAddress(string host, out IPAddress ip)
        {
            ip = null;
            var parts = host?.Split('.');
            return parts?.Length == 4 && parts.All(p => p.Length > 0 && p.Length <= 3 && p.All(c => c >= '0' && c <= '9') && byte.TryParse(p, out _))
                && IPAddress.TryParse(string.Join(".", parts.Select(p => byte.Parse(p).ToString())), out ip);
        }
        void BeginText(string page, string parent = null)
        {
            Page = page; nameParent = parent; Selected = 0; status = null; selectText = true;
            draft = page == NamePage ? PlayerPrefs.GetString(Prefs + ".playerName", "") : address;
            OpenPilotKeyboard();
        }
        void OpenPilotKeyboard() => GetComponent<DeviceControls>().OpenText(Page, draft, Page == AddressPage);
        void ReadPilotText(ref Controls c)
        {
            if (c.selectAll) selectText = true;
            if (c.replaceText != null) { draft = ""; selectText = false; Selected = 0; }
            string input = c.replaceText ?? c.typed ?? "";
            if (c.erase && !input.Contains('\b')) input += "\b";
            foreach (char ch in input)
            {
                if (ch != '\b' && (ch == '<' || ch == '>' || char.IsControl(ch) || Page == AddressPage && (ch < '0' || ch > '9') && ch != '.')) continue;
                if (selectText) { draft = ""; selectText = false; }
                if (ch == '\b')
                {
                    if (draft.Length > 0) draft = draft.Remove(char.IsLowSurrogate(draft[draft.Length - 1]) && draft.Length >= 2 ? draft.Length - 2 : draft.Length - 1);
                }
                else if (draft.Length < (Page == AddressPage ? 15 : 24)) draft += ch;
            }
            if (draft.Length > 0 && char.IsHighSurrogate(draft[draft.Length - 1])) draft = draft.Remove(draft.Length - 1);
            if (input.Length > 0) { Selected = 0; c.up = c.down = false; c.menuAcross = 0; status = null; }
            c.voice = c.cheats = false;
        }
        void ChooseServer(string host)
        {
            if (!ValidAddress(host, out var ip)) { status = "Enter four numbers from 0 to 255, separated by dots."; return; }
            address = ip.ToString(); Page = PartyDifficulty; Selected = (int)guestLevel; status = null;
        }
        void NearbyChoice()
        {
            string item = Items[Selected];
            if (!NearbyPage)
            {
                SetupLink();
                if (Page == Settings || Title) BeginText(NamePage, Page);
                else if (!InParty && !HasPilotName) BeginText(NamePage, Nearby);
                else { Page = Nearby; Selected = 0; status = null; }
                return;
            }
            if (item == "Back" && !(EditingPilot && Selected == 0)) { Back(); return; }
            if (Page == NamePage)
            {
                var name = draft.Trim();
                if (name.Length == 0) { status = "Enter your player name to continue."; return; }
                localName = name;
                PlayerPrefs.SetString(Prefs + ".playerName", name); PlayerPrefs.Save();
                if (nameParent == Settings)
                {
                    if (link.Hosting) Discover(true);
                    Back();
                }
                else
                {
                    Page = Nearby; Selected = 0; status = null;
                    if (Title) Discover();
                }
            }
            else if (Page == AddressPage) ChooseServer(draft.Trim());
            else if (Page == PartyDifficulty)
            {
                guestLevel = (Difficulty)Selected;
                PlayerPrefs.SetInt(Prefs + ".nearbyDifficulty", Selected);
                JoinNearby(address, guestLevel);
            }
            else if (item == "Cancel connection" || item == "Stop hosting") { if (link.Hosting) Write(); CloseNearby(); if (Title) Discover(); }
            else if (item == NamePage) BeginText(NamePage, Nearby);
            else if (item == "Start hosting") { OpenNearby(); if (link.Hosting) Resume(); }
            else if (item == "Leave expedition") LeaveGuest();
            else if (item == AddressPage) BeginText(AddressPage);
            else if (discovery != null) foreach (var offer in discovery.Offers.ToArray()) if (offer.name == item) { ChooseServer(offer.address); break; }
        }
        void CloseNearby()
        {
            discovery?.Dispose(); discovery = null; link.Dispose();
            joining = guest = hostPaused = false; advertised = -1; status = null;
            Array.Clear(pilots, 0, pilots.Length); Array.Clear(crewBooks, 0, crewBooks.Length);
            foreach (var trail in shotTrails) if (trail != null) Destroy(trail.gameObject);
            foreach (var figure in figures.Concat(parkedShips)) if (figure != null) Destroy(figure.gameObject);
            sentTerrain.Clear(); incomingTerrain.Clear(); ClearEncounters();
            latest = null; latestShared = arriving = pendingSystem = null;
        }
        void LeaveGuest()
        {
            CloseNearby(); GodMode = false; save = Read(Slot); Title = true; Page = null;
            StartCoroutine(LoadExpedition(true));
        }
        void OnApplicationQuit() { if (link.Hosting && Ready && !Title) Write(); }
        void OnDestroy() { CloseNearby(); }
        void Send(int seat, char kind, object data) => link.Send(seat, kind + JsonUtility.ToJson(data));
        void Receive(int seat, string message)
        {
            if (message.Length < 2) return;
            try
            {
                char kind = message[0]; string json = message.Substring(1);
                if (link.Hosting)
                {
                    if (json.Length > (kind == 'P' ? 4096 : 2048)) { link.Drop(seat, "Invalid pilot message"); return; }
                    if (kind == 'H' && crewBooks[seat] == null)
                    {
                        var h = JsonUtility.FromJson<Hello>(json);
                        if (h == null || h.protocol != Protocol || h.generator != Generator) { link.Send(seat, "!Incompatible networking or world generation version"); return; }
                        if (!Guid.TryParseExact(h.id, "N", out _) || h.name == null || h.name.Length > 24 || crewBooks.Any(b => b?.id == h.id))
                        { link.Send(seat, "!Pilot identity is already in use or invalid"); return; }
                        save.guests ??= new List<GuestBook>();
                        var book = save.guests.Find(b => b.id == h.id);
                        if (book == null) { book = new GuestBook { id = h.id }; save.guests.Add(book); }
                        book.credit.Device = save.partyId + "-" + h.id;
                        crewBooks[seat] = book; lastContact[seat] = Time.unscaledTime;
                        if (book.berth == 0 || crewBooks.Any(b => b != null && b != book && b.berth == book.berth))
                        {
                            book.berth = Enumerable.Range(1, NearbyLink.Places - 1).First(n => !crewBooks.Any(b => b != null && b != book && b.berth == n));
                            book.homeBerth = default;
                        }
                        var initial = WorldState(seat);
                        if (book.seed == Seed && (book.stage == Stage || book.last?.buried == true) && book.last?.missionReset == save.missionReset && book.last.Valid(System.Bodies.Length) && book.last.health > 0 && book.last.hull > 0)
                        {
                            initial.returning = book.last;
                            if (book.last.buried)
                            {
                                var terrain = System.Bodies[book.last.world];
                                float3 up = math.normalize(book.last.at);
                                if (terrain.DigRecoveryHole(up)) book.last.at = up * terrain.Descriptor.GroundRadius(up);
                            }
                        }
                        Send(seat, 'W', initial); Send(seat, 'C', book);
                        for (int w = 0; w < System.Bodies.Length; w++)
                            if (!System.Descriptor.bodies[w].minorMoon || System.Descriptor.bodies[w].blasts.Length > 0) SendTerrain(seat, w);
                        return;
                    }
                    if (crewBooks[seat] == null) return;
                    lastContact[seat] = Time.unscaledTime;
                    if (kind == 'P')
                    {
                        var p = JsonUtility.FromJson<Pilot>(json);
                        if (p?.missionReset == save.missionReset && p.Valid(System.Bodies.Length))
                        {
                            var before = pilots[seat];
                            p.name = new string(p.name.Where(c => !char.IsControl(c) && c != '<' && c != '>').ToArray());
                            if (p.name.Length == 0) p.name = "Explorer";
                            p.seat = seat; pilots[seat] = p;
                            var book = crewBooks[seat];
                            if (book.seed != Seed) book.helpedStage = -1;
                            book.seed = Seed; book.stage = Stage; book.last = p;
                            if (!SimPaused && !p.idle && Stage == Campaign.Citadel && Outpost.Fallen && p.world == Outpost.World && before?.world == p.world
                                && Outpost.Rooms.InsideCitadel(Outpost.Local(before.at)) && !Outpost.Rooms.InsideCitadel(Outpost.Local(p.at))
                                && (Outpost.Local(p.at).z <= -329 || Outpost.Rooms.walls[Outpost.Rooms.escapeWall].broken && Outpost.Local(p.at).z > 900))
                            { PartyObjective(Feat.EmergencyExit); Advance(); }
                        }
                    }
                    else if (!SimPaused && pilots[seat] is Pilot p && !p.idle)
                    {
                        if (kind == 'S' && !p.buried && !Buried && !Tutorial.Locked) RemoteShot(seat, p, JsonUtility.FromJson<Shot>(json));
                        if (kind == 'E' && Stage == Campaign.Recovery && p.world == SolarSystemDescriptor.Home && !p.flying
                            && Campaign.Has(save.kit, Gear.Orbiter) && p.hasShip && math.distance(p.at, p.shipAt) < Player.BoardingRange + 2)
                        { PartyObjective(Feat.CatchARide); Advance(); }
                        else if (kind == 'E' && !p.flying && p.world == Outpost.World && Outpost.EquipmentReady && math.distance(p.at, Outpost.Prize) < 7) Advance();
                        if (kind == 'A' && !p.flying && p.world == Outpost.World && Outpost.Fallen && math.distance(p.at, Outpost.Prize) < 7) Outpost.ArmDemolition();
                    }
                    return;
                }
                lastHost = Time.unscaledTime;
                if (kind == '!') { CloseNearby(); status = json; Page = Nearby; Selected = 0; Discover(); return; }
                if (kind == 'W')
                {
                    var world = JsonUtility.FromJson<Shared>(json);
                    if (!guest || world.seed != (pendingSystem?.seed ?? Seed) || world.depth != (pendingSystem?.depth ?? Depth)
                        || world.missionReset != (pendingSystem?.missionReset ?? save.missionReset))
                    {
                        incomingTerrain.Clear(); latest = null; latestShared = null;
                        if (guest && !Ready) pendingSystem = world; else LoadGuestWorld(world);
                    }
                    else if (Ready && arriving == null && pendingSystem == null) ApplyWorld(world, true);
                    else latestShared = world;
                    // A damage or credit message can follow while the guest is still loading.
                    GodMode = world.invulnerable; save.usedCheats = world.cheated;
                }
                else if (kind == 'X' && guest && Ready)
                {
                    var death = JsonUtility.FromJson<Wreck>(json);
                    if (death.world == System.Reference) Battle.ShowWreck(death.foe);
                }
                else if (kind == 'I' && guest && Ready) ShowImpact(JsonUtility.FromJson<StrikeEffect>(json));
                else if (kind == 'V' && guest && Ready) ShowShot(JsonUtility.FromJson<ShotTrace>(json));
                else if (kind == 'F' && guest) latest = JsonUtility.FromJson<Frame>(json);
                else if (kind == 'T' && guest) { var t = JsonUtility.FromJson<TerrainFrame>(json); incomingTerrain[t.world] = t.marks; }
                else if (kind == 'D' && guest && Ready && float.TryParse(json, global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out float hit)) Player.Hurt(hit, "Downed during the expedition");
                else if (kind == 'C' && guest)
                {
                    var own = JsonUtility.FromJson<GuestBook>(json);
                    if (own == null || own.id != guestId) return;
                    if (!save.usedCheats) collection.Book.Merge(own.credit);
                    GainExperience(math.max(0, own.experience - receivedExperience));
                    receivedExperience = math.max(receivedExperience, own.experience); WritePersonal();
                }
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException || e is OverflowException)
            { link.Drop(seat, "Incompatible expedition data"); }
        }
        void LoadGuestWorld(Shared world)
        {
            guest = hostPaused = true; confirmedClock = world.clock; joining = false; Title = Dead = false; Page = null;
            arriving = world; pendingSystem = null;
            save = new Save { seed = world.seed, depth = world.depth, difficulty = guestLevel };
            progressKey = Prefs + ".expedition." + (world.expedition ?? world.seed.ToString()) + "." + guestId;
            var progress = JsonUtility.FromJson<PersonalProgress>(PlayerPrefs.GetString(progressKey, "{}"));
            save.progression = progress?.levels ?? new Progression(); receivedExperience = progress?.credited ?? 0;
            save.progression.perks ??= new List<Perk>();
            ApplyWorld(world, false); StartCoroutine(LoadExpedition(false));
        }
        Pilot Arrival => !string.IsNullOrEmpty(arriving?.returning?.name) ? arriving.returning : arriving?.host;
        void ApplyWorld(Shared w, bool running)
        {
            bool stageChanged = Stage != w.stage;
            bool ruinsChanged = !running || JsonUtility.ToJson(new RuinsList { values = Ruins }) != JsonUtility.ToJson(new RuinsList { values = w.ruins });
            if (ruinsChanged) save.ruins = w.ruins;
            int priorKit = save.kit;
            save.homeBerth = w.homeBerth;
            save.legacyRoute = w.legacyRoute;
            save.shortEarthRoute = w.shortEarthRoute;
            save.longEarthRoute = w.longEarthRoute;
            save.stage = w.stage; save.kit = w.kit; save.clock = w.clock; save.gate = w.gate;
            save.usedCheats = w.cheated; save.presence = w.presence; save.colonies = w.colonies; save.fall = w.fall;
            GodMode = w.invulnerable;
            bool mend = save.mends != w.mends, refit = save.refits != w.refits;
            save.missionReset = w.missionReset; save.mends = w.mends; save.refits = w.refits;
            if (!running) return;
            SetMoonfall(System.Descriptor);
            if (stageChanged || ruinsChanged) Outpost.Settle(rebuild: ruinsChanged);
            ApplyRecovery(w.recovery);
            if (refit && !Campaign.Has(priorKit, Gear.Ship) && Campaign.Has(save.kit, Gear.Ship) && !Player.flying && System.Reference == SolarSystemDescriptor.Home) Player.Park(math.normalizesafe(save.homeBerth, Campaign.Site(System.Descriptor, 0)));
            Player.kit = save.kit;
            if (refit) Player.fitted = Suit.Default(save.kit);
            else Player.fitted = (Player.fitted & save.kit) | (Suit.Default(save.kit) & ~priorKit);
            if (mend) Mend();
            Frontier.Settle();
            if (stageChanged)
            {
                Stow();
                if (Stage == Campaign.Won) Hermit.Remark(Hermit.Briefing);
            }
        }
        [Serializable] class RuinsList { public List<Ruin> values; }

        float3 GuestHole(int seat)
        {
            // Each of the three guest seats has its own crater, including on reconnect.
            float3 centre = burial.localPosition, forward = burial.localRotation * Vector3.forward, up = math.normalizesafe(centre);
            float3 side = math.normalizesafe(math.cross(up, forward));
            float3 bearing = seat == 3 ? -forward : seat == 1 ? side : -side;
            var terrain = System.Bodies[System.Reference];
            var body = System.ReferenceBody;
            float3 direction = math.normalize(centre + 20 * bearing);
            // On a coast, try dry ground in the same seat's sector before making a shelf.
            for (int i = 0; i < 9; i++)
            {
                float angle = (i % 3 == 0 ? 0 : i % 3 == 1 ? -1 : 1) * 0.25f;
                var spot = math.normalize(centre + (20 + 4 * (i / 3)) * math.rotate(quaternion.AxisAngle(up, angle), bearing));
                if (body.GroundRadius(spot) > body.SeaRadius + 1 && terrain.DigRecoveryHole(spot))
                    return spot * body.GroundRadius(spot);
            }
            terrain.DigRecoveryHole(direction);
            return direction * body.GroundRadius(direction);
        }

        void Arrive(Pilot host, bool exact = false)
        {
            var body = System.ReferenceBody;
            bool inOrbit = body.kind == BodyKind.Rock && math.length(host.at) > body.radius * Shapes.AirTop(body) + 5;
            Player.flying = Player.Has(Gear.Ship) && (host.flying || !exact && inOrbit);
            float3 side = math.rotate(host.rotation, new float3(1, 0, 0));
            float offset = link.Seat % 2 == 0 ? -1 : 1;
            float3 spot = host.at + side * offset * (Player.flying ? 24 * (1 + (link.Seat - 1) / 2) : 1.6f + link.Seat * 0.4f);
            if (exact) spot = host.at;
            if (Player.flying)
            {
                Player.ship.position = spot; Player.ship.rotation = host.rotation; Player.ship.velocity = host.velocity; Player.ship.landed = false;
            }
            else
            {
                if (Outpost.Rooms != null && Outpost.World == System.Reference) spot = Outpost.Resolve(host.at, spot, Combat.PersonRadius, out _);
                float3 up = math.normalizesafe(spot, math.up()), facing = Walker.Project(math.rotate(host.rotation, math.forward()), up);
                if (math.lengthsq(facing) < 0.001f) facing = math.cross(up, math.abs(up.y) > 0.9f ? math.forward() : math.up());
                Player.walker = Walker.Spawn(System.ReferenceBody, spot, facing);
                Player.walker.position = exact ? spot : math.normalizesafe(spot) * math.max(math.length(spot), math.length(Player.walker.position));
                if (Player.Has(Gear.Ship) && body.kind == BodyKind.Rock)
                {
                    float3 landing = Outpost.Rooms != null && Outpost.World == System.Reference && Outpost.Rooms.Fits(Outpost.Local(spot), Combat.PersonRadius, true)
                        ? Outpost.Exit : spot;
                    if (exact && host.hasShip)
                    {
                        Player.ship.landed = host.shipLanded;
                        Player.ship.position = host.shipAt; Player.ship.rotation = host.shipRotation;
                    }
                    else if (System.Reference == SolarSystemDescriptor.Home && math.any(save.homeBerth != 0)) Player.Park(save.homeBerth);
                    else Player.Park(landing + side * offset * (24 + math.max(0, link.Seat) * 12));
                }
            }
            System.Focus = Player.Position; Player.Calibrate();
        }
        void SendTerrain(int seat, int world) => Send(seat, 'T', new TerrainFrame { world = world, marks = System.Descriptor.bodies[world].blasts });
        void PumpNearby()
        {
            if (!wired) return;
            link.Poll(); discovery?.Poll();
            float now = Time.unscaledTime;
            if (joining && link.Error != null) { status = link.Error; joining = false; Discover(); }
            if (joining && link.Connected && status != "Receiving expedition")
            {
                Send(0, 'H', new Hello { protocol = Protocol, generator = Generator, id = guestId, name = localName, difficulty = guestLevel });
                status = "Receiving expedition"; lastHost = now;
            }
            if (joining && link.Connected && now - lastHost > 10) link.Drop(0, "Host did not answer");
            if (!Ready)
            {
                if (guest && link.Connected && now >= nextFrame) { link.Send(0, "K1"); nextFrame = now + 1; }
                return;
            }
            if (link.Hosting)
            {
                for (int i = 1; i < pilots.Length; i++)
                    if (lastContact[i] >= 0 && now - lastContact[i] > (crewBooks[i] == null ? 8 : 45)) link.Drop(i, "Pilot timed out");
                if (now >= nextCheckpoint && link.Count > 0 && !SimPaused)
                { nextCheckpoint = now + 15; Write(); }
            }
            if (guest)
            {
                if (pendingSystem != null) { LoadGuestWorld(pendingSystem); return; }
                if ((arriving?.recovery?.buried == true || arriving?.returning?.buried == true) && !incomingTerrain.ContainsKey(Arrival.world))
                {
                    if (link.Connected && now - lastHost > 12) link.Drop(0, "Host disconnected");
                    hostPaused = true;
                    return;
                }
                foreach (var entry in incomingTerrain)
                    if ((uint)entry.Key < System.Bodies.Length) System.Bodies[entry.Key].RestoreGround(entry.Value);
                incomingTerrain.Clear();
                if (arriving != null)
                {
                    var at = Arrival; bool returning = at == arriving.returning;
                    if (Stage <= Campaign.Stranger && math.any(arriving.robot != 0)) Hermit.PlaceRescue(arriving.robot, arriving.robotFacing);
                    if ((arriving.recovery?.buried == true && !returning) || returning && at.buried)
                    {
                        rebuildingUnderground = true;
                        Player.flying = false;
                        float3 hole = returning ? at.at : arriving.hole;
                        Player.walker = Walker.Spawn(System.ReferenceBody, hole, Hermit.Position - hole);
                        Player.walker.position = hole;
                        Player.Calibrate(); CoverHole(); OpenRubble(returning ? at.dug : 0); System.Focus = Player.Position;
                    }
                    else
                    {
                        Arrive(at, returning);
                        if (!returning && !Player.flying && Stage == Campaign.Stranger)
                            Player.walker.forward = math.normalizesafe(Walker.Project(Hermit.Position - Player.Position, math.normalize(Player.Position)), Player.walker.forward);
                    }
                    if (Player.ShipOverhead) Stow();
                    else if (Player.Has(Gear.Ship) && !Player.flying && System.Reference == SolarSystemDescriptor.Home && burial != null) Player.Park(save.homeBerth);
                    ApplyRecovery(arriving.recovery);
                    if (returning)
                    {
                        if (at.mends == save.mends)
                        {
                            Player.health = math.clamp(at.health, 1, Player.MaxHealth); Player.hull = math.clamp(at.hull, 1, Player.MaxHull);
                        }
                        Player.energy = math.clamp(at.energy, 0, Player.MaxEnergy);
                    }
                    arriving = null;
                }
                if (latestShared != null) { ApplyWorld(latestShared, true); latestShared = null; }
                if (latest != null)
                {
                    hostPaused = latest.paused; confirmedClock = latest.clock; System.RestoreClock(confirmedClock);
                    Array.Clear(pilots, 0, pilots.Length);
                    foreach (var p in latest.pilots) if ((uint)p.seat < pilots.Length && p.Valid(System.Bodies.Length)) pilots[p.seat] = p;
                    if (latest.world == System.Reference && latest.stage == Stage)
                    {
                        ApplyRecovery(latest.recovery);
                        Battle.Foes.Clear(); Battle.Foes.AddRange(latest.foes);
                        Battle.Bolts.Clear(); Battle.Bolts.AddRange(latest.bolts);
                        Outpost.ApplyParty(latest.left, latest.escape, latest.doors);
                        Frontier.ShowParty(latest.allies, latest.collapse);
                    }
                    latest = null;
                }
                if (now - lastHost > 2 || !link.Connected) { hostPaused = true; System.RestoreClock(confirmedClock); }
                if (now - lastHost > 12 && link.Connected) link.Drop(0, "Host disconnected");
            }
            for (int i = 0; i < shotTrails.Length; i++)
                if (shotTrails[i] != null && shotTrails[i].enabled && Time.time >= trailEnds[i]) shotTrails[i].enabled = false;
            if (now >= nextFrame && (guest || link.Hosting))
            {
                nextFrame = now + 0.1f;
                if (link.Hosting)
                {
                    if (advertised != link.Count) Discover(true);
                    pilots[0] = LocalPilot();
                    if (link.Count > 0) BroadcastFrame();
                }
                else if (link.Connected) Send(0, 'P', LocalPilot());
            }
            for (int i = 0; i < pilots.Length; i++)
            {
                var p = pilots[i];
                bool show = p != null && i != link.Seat && p.world == System.Reference && math.distancesq(p.at, Player.Position) < 10000f * 10000f;
                bool parked = p?.hasShip == true && i != link.Seat && !p.flying;
                Vector3 shipAt = parked ? ScenePosition(p, ship: true) : Vector3.zero;
                parked &= (shipAt - (Vector3)(Player.Position - System.Anchor)).sqrMagnitude < 10000f * 10000f;
                if (parked && parkedShips[i] == null)
                {
                    parkedShips[i] = Models.Ship();
                    parkedShips[i].SetParent(transform, false);
                }
                if (parkedShips[i] != null)
                {
                    parkedShips[i].gameObject.SetActive(parked);
                    if (parked) parkedShips[i].SetPositionAndRotation(shipAt, p.world == System.Reference ? p.shipRotation : math.mul(System.Descriptor.Turn(p.world, System.Reference, System.Clock), p.shipRotation));
                }
                if (!show) { if (figures[i] != null) figures[i].gameObject.SetActive(false); continue; }
                bool replaced = figures[i] == null || shipFigures[i] != p.flying || !figures[i].gameObject.activeSelf;
                if (figures[i] == null || shipFigures[i] != p.flying)
                {
                    if (figures[i] != null) Destroy(figures[i].gameObject);
                    figures[i] = p.flying ? Models.Ship() : Models.Traveller(); shipFigures[i] = p.flying;
                    figures[i].SetParent(transform, false);
                    if (!p.flying) figures[i].gameObject.AddComponent<MachineMotion>();
                }
                var figure = figures[i];
                figure.gameObject.SetActive(true);
                bool tracked = !p.flying && p.suit?.tracked == true;
                if (!p.flying && figure.TryGetComponent(out MachineMotion motion))
                {
                    motion.crewPose = tracked ? p.suit : null;
                    motion.lean = tracked ? (Vector3)p.suit.lean : Vector3.zero;
                    motion.crouch = tracked ? p.suit.crouch : 0;
                    motion.speed = p.idle ? 0 : math.length(p.velocity);
                    motion.weapon = p.weapon; motion.strikingHand = math.clamp(p.hand, 0, 1);
                    motion.strike = math.saturate(p.strike); motion.aimPitch = math.clamp(p.pitch, -90, 90);
                    motion.waistYaw = math.clamp(p.waist, -85, 85);
                }
                Vector3 at = ScenePosition(p) + (tracked ? (Vector3)p.suit.offset : Vector3.zero);
                float t = replaced || (figure.position - at).sqrMagnitude > 10000 ? 1 : 1 - Mathf.Exp(-24 * Time.unscaledDeltaTime);
                figure.SetPositionAndRotation(Vector3.Lerp(figure.position, at, t), Quaternion.Slerp(figure.rotation, tracked ? p.suit.feet : p.rotation, t));
            }
        }
        void BroadcastFrame()
        {
            var changes = new List<int>();
            for (int w = 0; w < System.Bodies.Length; w++)
            {
                var marks = System.Descriptor.bodies[w].blasts;
                if (sentTerrain.TryGetValue(w, out var prior) ? marks != prior : marks.Length > 0) changes.Add(w);
                sentTerrain[w] = marks;
            }
            for (int i = 1; i < pilots.Length; i++)
            {
                if (crewBooks[i] == null) continue;
                if (worldDirty)
                {
                    Send(i, 'W', WorldState(i));
                    if (Buried && !changes.Contains(System.Reference)) SendTerrain(i, System.Reference);
                }
                foreach (int world in changes) SendTerrain(i, world);
                var p = pilots[i] ?? pilots[0];
                var area = EncounterAt(p.world);
                Send(i, 'F', new Frame { recovery = Opening, clock = System.Clock, paused = SimPaused, world = p.world, stage = Stage,
                    pilots = pilots.Where(pilot => pilot != null).ToArray(), left = Outpost.Left, escape = Outpost.Escape,
                    doors = Outpost.BrokenWalls(), collapse = Frontier.CollapseTime,
                    allies = p.world == System.Reference ? Frontier.VisibleAllies() : null,
                    foes = area.foes.Where(f => math.distancesq(f.position, p.at) < 6500f * 6500f).Take(160).ToArray(),
                    bolts = area.bolts.Where(b => math.distancesq(b.position, p.at) < 4000f * 4000f).Take(128).ToArray() });
            }
            worldDirty = false;
        }
        [Serializable] class PersonalProgress { public Progression levels; public int credited; }
        void WritePersonal()
        {
            if (progressKey == null) return;
            if (receivedExperience == 0 && Progression.level == 1 && Progression.experience == 0 && Progression.ranks.All(rank => rank == 0))
                PlayerPrefs.DeleteKey(progressKey);
            else PlayerPrefs.SetString(progressKey, JsonUtility.ToJson(new PersonalProgress { levels = Progression, credited = receivedExperience }));
        }
        void PartyInterrupted(bool value)
        {
            interrupted = value;
            if (!value || !link.Hosting || !Ready) return;
            Write(); pilots[0] = LocalPilot(); BroadcastFrame(); link.Poll();
        }
    }
}
