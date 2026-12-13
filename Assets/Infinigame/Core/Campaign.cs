using System;
using System.Linq;
using Unity.Mathematics;

namespace Infinigame.Core
{
    // What a mission can leave the player with.
    public enum Gear
    {
        Suit, Thrusters, Beams, Stealth, Capacitor, Ship, Orbiter, Shield, Missiles, Plating, Lance, Mender, Rail, Armour, Bulkheads, Nukes, GateParts, BackMissiles, Nova, ShipRail,
    }

    // One step of the game: where it is, who holds it and what is there to be won.
    public struct Mission
    {
        // its name, the world it is on, what the player is told to do and what the hermit has to say of it
        public string name, world, task, brief;
        // who has to be killed there, and how many of them
        public FoeKind guards;
        public int count;
        public Gear[] wins;
    }

    // Stable gear bit positions keep equipment compatible with older saves.
    public static class Campaign
    {
        public const int Buried = 0, Stranger = 1, FirstBurrow = 2, SecondBurrow = 3, ThirdBurrow = 4, Recovery = 5, Tower = 6, Citadel = 9, Won = 10;

        public static int Minds(int stage) => stage == SecondBurrow ? 2 : stage == ThirdBurrow || stage == Citadel ? 3 : 1;

        public static int OuterDefences(int stage) => stage < Tower || stage >= Citadel ? 0 : 2 * (stage - Tower + 1);

        public static int MigrateStage(int stage, int version = 1)
        {
            if (version < 2) stage = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 8, 8, 9, 9, 10, 11, 12 }[math.clamp(stage, 0, 15)];
            if (version < 3) stage = stage == 4 ? Recovery : stage >= 5 ? stage + 1 : stage;
            return version < 5 && stage >= Citadel ? math.max(Citadel, stage - 3) : stage;
        }

        public static Mission[] Missions { get; internal set; } = Array.Empty<Mission>();

        // Everything won by the missions before this one, as a set of bits.
        public static int Kit(int stage, uint? route = null) => Enumerable.Range(0, math.min(stage, Missions.Length)).SelectMany(i => Missions[MissionIndex(i, route)].wins)
            .Aggregate(1 << (int)Gear.Suit, (kit, gear) => kit | 1 << (int)gear);

        public static int MissionIndex(int stage, uint? route)
        {
            if (!route.HasValue || stage < Tower || stage >= Citadel) return stage;
            // Consecutive systems reverse the order and start at a seeded point in the cycle.
            int first = (int)(math.hash(new uint2(route.Value, 0x87B3u)) % 3);
            return Tower + (first + (stage - Tower) * (1 + (int)(route.Value & 1))) % 3;
        }

        public static bool Has(int kit, Gear gear) => (kit & 1 << (int)gear) != 0;

        public static string Name(Gear gear) => gear switch
        {
            Gear.Suit => "POWERED ARMOUR", Gear.Thrusters => "SUIT THRUSTERS", Gear.Beams => "GAUNTLET BEAMS", Gear.Stealth => "A CLOAK", Gear.Capacitor => "A CAPACITOR",
            Gear.Orbiter => "AN ORBITAL DRIVE", Gear.Shield => "A RADIATION SHIELD", Gear.Missiles => "SEEKER MISSILES", Gear.Plating => "HEAT PLATING", Gear.Mender => "A HULL MENDER",
            Gear.Rail => "A RAIL GAUNTLET", Gear.Armour => "HEAVY PLATE", Gear.Bulkheads => "BULKHEADS", Gear.Nukes => "NUCLEAR TORPEDOES", Gear.GateParts => "MOON ENGINE PLANS",
            Gear.Lance => "TWIN BEAMS", Gear.Nova => "HEMISPHERE LASERS", Gear.ShipRail => "SHIP RAILGUN", Gear.Ship => "YOUR SHIP", Gear.BackMissiles => "BACK MISSILES", _ => gear.ToString().ToUpperInvariant(),
        };

        // What a mission wins, for the news of it: "A, B AND C".
        public static string Spoils(int stage)
        {
            var names = Missions[stage].wins.Select(Name).ToArray();
            return names.Length < 2 ? string.Concat(names) : $"{string.Join(", ", names.Take(names.Length - 1))} AND {names[names.Length - 1]}";
        }

        public static int FinalMoon(SolarSystemDescriptor system)
        {
            // Both generators reserve the outermost planet for the shield.
            int planet = system.Planets.Last();
            return Enumerable.Range(1, system.bodies.Length - 1).Where(i => system.bodies[i].orbit.parent == planet)
                .OrderByDescending(i => system.bodies[i].radius).First();
        }

        // The body a mission is on. The citadel is its own.
        public static int World(SolarSystemDescriptor system, int stage)
        {
            if (stage == Citadel) return Array.FindIndex(system.bodies, body => body.kind == BodyKind.Station);
            if (!system.generated) return Array.FindIndex(system.bodies, body => body.name == Missions[stage].world);
            if (stage < Tower) return SolarSystemDescriptor.Home;
            return system.destinations[stage - Tower];
        }

        // The spot on that body's ground where the mission is. On the home world they lead away
        // from where the player wakes, each further than the last and the last round the far side.
        public static float3 Site(SolarSystemDescriptor system, int stage)
        {
            // Fix every site before a landing pad or weapon can alter the terrain.
            if (system.missionSites.Count == 0)
                for (int i = 0; i <= Citadel; i++) system.missionSites[i] = FindSite(system, i);
            return system.missionSites[stage];
        }

        static float3 FindSite(SolarSystemDescriptor system, int stage)
        {
            int world = World(system, stage);
            var body = system.bodies[world];
            if (stage == Citadel) return new float3(0, 1, 0);
            if (world != SolarSystemDescriptor.Home) return body.FindLanding(system.seed + (uint)stage);
            float3 landing = body.FindLanding(system.seed + 1u);
            if (stage == Buried) return landing;
            if (stage == Stranger)
            {
                float3 east = math.normalizesafe(math.cross(landing, new float3(0.2f, 0.9f, 0.4f)));
                for (int i = 0; i < 256; i++)
                {
                    float3 near = math.normalize(landing + math.rotate(quaternion.AxisAngle(landing, i * 2.399963f), east) * ((9 + i % 4 * 4) / body.radius));
                    if (body.GroundRadius(near) > body.SeaRadius + 3 && math.dot(body.GroundNormal(near), near) > 0.94f) return near;
                }
                return landing;
            }
            if (stage < Tower)
            {
                float3 previous = system.missionSites[stage - 1], origin = previous * body.GroundRadius(previous);
                bool crossCountry = stage == ThirdBurrow && !system.generated && !system.shortEarthRoute;
                float budget = crossCountry ? (system.longEarthRoute ? 1800 : 960) : stage <= SecondBurrow ? 300 : 800;
                float3 onward = math.normalizesafe(Walker.Project(previous - landing, previous), math.normalizesafe(math.cross(previous, new float3(0.2f, 0.9f, 0.4f))));
                float before = math.distance(previous, landing) * body.radius;
                // Allow for the longest chamber, the three guest craters and their rims.
                const float spawnClearance = 88;
                float3 Destination(float3 heading, float metres)
                {
                    float angle = metres / body.radius;
                    return crossCountry ? previous * math.cos(angle) + heading * math.sin(angle) : math.normalize(previous + heading * angle);
                }
                float3 fallback = Destination(onward, 0.8f * budget);
                float best = float.NegativeInfinity;
                for (int i = 0; i < 1800; i++)
                {
                    float bearing = i == 0 ? 0 : i < 600 ? math.sin(i * 2.399963f) * 1.3f : i * 2.399963f;
                    float distance = budget * (i == 0 ? 0.8f : (crossCountry ? 0.75f : 0.35f) + (crossCountry ? 0.2f : 0.6f) * ((i * 0.618034f) % 1));
                    float3 at = Destination(math.rotate(quaternion.AxisAngle(previous, bearing), onward), distance);
                    float height = body.GroundRadius(at);
                    float fromSpawn = math.distance(at, landing) * body.radius;
                    float leg = math.distance(at * height, origin);
                    if (fromSpawn < spawnClearance || leg > budget - 50 || crossCountry && leg < (system.longEarthRoute ? 1200 : 710)) continue;
                    if (height > best) { best = height; fallback = at; }
                    if (height <= body.SeaRadius + 3 || math.dot(body.GroundNormal(at), at) < 0.95f
                        || i < 600 && fromSpawn < before + 30) continue;
                    return at;
                }
                // On a steep coast prefer the highest candidate clear of the recovery site.
                return fallback;
            }
            float metres = 0.85f * math.PI * body.radius;
            float3 heading = math.rotate(quaternion.AxisAngle(landing, 2.1f * stage), math.normalize(math.cross(landing, new float3(0.2f, 0.9f, 0.4f))));
            return body.FindSite(math.rotate(quaternion.AxisAngle(math.cross(landing, heading), metres / body.radius), landing));
        }
    }
}
