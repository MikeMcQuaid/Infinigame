using System;
using System.Collections.Generic;
using System.Linq;
using Infinigame.Core;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Infinigame
{
    // Draws one body. Its surface is a quadtree of patches on each cube face, built in jobs and
    // swapped in as the camera moves: ground for a rocky world, cloud tops for a giant. Round that
    // go whatever the body has of sea, rings, air, cloud and polar lights. The sun is a glowing sphere.
    // From far off rings are a banded sheet of dust; RingField draws the rocks they are made of.
    public class CelestialBody : MonoBehaviour
    {
        class Patch
        {
            public MeshRenderer renderer;
            public Mesh mesh;
            public Mesh.MeshDataArray data;
            public JobHandle job;
            // stale: the ground under it has been blown about since it was last built
            public bool building, ready, stale;
        }

        public BodyDescriptor Descriptor { get; private set; }
        public int PatchCount => patches.Count;

        // Whether the player is in this body's frame. Set by SolarSystem. Only that body has haze,
        // plants and animals close enough to matter.
        [NonSerialized] public bool IsReference;
        public event Action<Blast> GroundChanged;

        readonly Dictionary<NodeId, Patch> patches = new Dictionary<NodeId, Patch>();
        readonly List<NodeId> draw = new List<NodeId>(), wanted = new List<NodeId>(), scratch = new List<NodeId>();
        readonly HashSet<NodeId> drawSet = new HashSet<NodeId>(), wantedSet = new HashSet<NodeId>();
        // the nodes whose finer children were drawn last frame and this: detail on show lingers
        HashSet<NodeId> shown = new HashSet<NodeId>(), showing = new HashSet<NodeId>();
        Func<NodeId, bool> isReady;
        Material terrain, water;
        MeshFilter sea;
        LodSettings lod;
        int tier = -1, maxDepth;

        public void Init(BodyDescriptor descriptor)
        {
            Descriptor = descriptor;
            name = descriptor.name;
            isReady = id => patches.TryGetValue(id, out var patch) && patch.ready;
            if (!descriptor.minorMoon) BuildSurface(descriptor);
        }

        void BuildSurface(BodyDescriptor descriptor)
        {
            float radius = descriptor.radius;
            GameObject Shell(string part, float size, Material material) =>
                Shapes.Part(transform, part, Shapes.Sphere(radius * size, 24), material, Vector3.zero, Vector3.one, false);

            if (descriptor.kind == BodyKind.Sun)
            {
                var glow = new Material(Resources.Load<Shader>("Sun"));
                glow.SetColor("_Colour", Shapes.SunColour(descriptor) * 7f);
                Shell("Surface", 1f, glow);
                // a star's ring is its asteroid belt: rocks, with no sheet of dust between them
                if (descriptor.ringOuter > 0f) gameObject.AddComponent<RingField>().Init(descriptor);
                return;
            }
            if (descriptor.kind == BodyKind.Station)
            {
                // The citadel is drawn as navigable rooms by Outpost.
                return;
            }
            if (descriptor.kind == BodyKind.Gate)
            {
                Models.Gate().SetParent(transform, false);
                return;
            }
            terrain = Shapes.Ground(descriptor);
            if (descriptor.kind == BodyKind.Rock)
            {
                // rock that has run molten, from a blast or a volcano, is a layer of its own over the rest
                terrain.SetTexture("_Albedo4", Textures.Albedo(Surface.Lava));
                terrain.SetTexture("_Normal4", Textures.Normal(Surface.Lava));
                gameObject.AddComponent<Scatter>().Init(descriptor);
            }
            foreach (Creature kind in Enum.GetValues(typeof(Creature)))
                if (Wildlife.Lives(descriptor, kind) && GetComponent<Creatures>() == null)
                    gameObject.AddComponent<Creatures>().Init(descriptor);

            if (descriptor.ringOuter > 0f)
            {
                var rings = new Material(Resources.Load<Shader>("Rings"));
                rings.SetColor("_Colour", Color.Lerp(Shapes.Colour(descriptor.ground), Color.white, 0.5f));
                rings.SetFloat("_Density", descriptor.ringDensity);
                rings.SetFloat("_PlanetRadius", radius);
                rings.SetFloat("_Seed", descriptor.terrain.offset.x);
                rings.SetTexture("_Profile", Shapes.RingProfile(descriptor));
                Shapes.Part(transform, "Rings", Shapes.Ring(descriptor.ringInner, descriptor.ringOuter, 128), rings, Vector3.zero, Vector3.one, false);
                gameObject.AddComponent<RingField>().Init(descriptor);
            }
            if (descriptor.air > 0f)
            {
                var air = new Material(Resources.Load<Shader>("Atmosphere"));
                air.SetColor("_SkyColour", Shapes.Colour(descriptor.sky));
                air.SetColor("_DuskColour", Shapes.Colour(descriptor.dusk));
                air.SetFloat("_PlanetRadius", radius);
                air.SetFloat("_CloudTop", descriptor.kind == BodyKind.Gas ? 1 : 0);
                air.SetFloat("_AtmosphereRadius", radius * Shapes.AirTop(descriptor));
                air.SetFloat("_Density", 2.2f * descriptor.air);
                Shell("Atmosphere", Shapes.AirTop(descriptor), air);
            }
            if (descriptor.cloud > 0f && descriptor.kind == BodyKind.Rock)
            {
                var clouds = new Material(Resources.Load<Shader>("Clouds"));
                clouds.SetFloat("_Cover", 1f - descriptor.cloud);
                // only a world with seas has weather; any other cloud takes the colour of its sky
                clouds.SetFloat("_Stormy", descriptor.SeaRadius > 0f ? 1f : 0f);
                clouds.SetColor("_Tint", descriptor.SeaRadius > 0f ? Color.white : Color.Lerp(Shapes.Colour(descriptor.sky), Color.white, 0.3f));
                Shell("Clouds", Shapes.CloudDeck(descriptor), clouds);
            }
            if (descriptor.kind == BodyKind.Gas) Shell("Cloud tops", 1, terrain);
            if (descriptor.SeaRadius == 0f) return;

            // a world with seas is alive, and its poles glow at night
            water = new Material(Resources.Load<Shader>("Water"));
            water.SetColor("_Shallow", Shapes.SeaColour(0f));
            water.SetColor("_Deep", Shapes.SeaColour(1f));
            water.SetTexture("_Waves", Textures.Normal(Surface.Water));
            water.SetTexture("_Foam", Textures.Albedo(Surface.Water));
            Shapes.Air(water, descriptor);
            sea = Shapes.Part(transform, "Sea", null, water, Vector3.zero, Vector3.one, false).GetComponent<MeshFilter>();
            var aurora = new Material(Resources.Load<Shader>("Aurora"));
            aurora.SetFloat("_Inner", radius * (Shapes.AirTop(descriptor) - 0.15f));
            aurora.SetFloat("_Outer", radius * (Shapes.AirTop(descriptor) - 0.01f));
            Shell("Aurora", Shapes.AirTop(descriptor), aurora);
        }

        public void SealBurrow(Burrow burrow)
        {
            if (!Descriptor.burrows.Any(existing => math.distancesq(existing.origin, burrow.origin) < 1))
            {
                Descriptor.burrows = Descriptor.burrows.Append(burrow).ToArray();
                if (TryGetComponent(out Scatter scatter)) scatter.ClearBurrow(burrow);
            }
            if (water == null) return;
            var frames = new Matrix4x4[8];
            for (int i = 0; i < math.min(8, Descriptor.burrows.Length); i++)
            {
                var cave = Descriptor.burrows[i];
                frames[i] = Matrix4x4.TRS(cave.origin, cave.rotation, Vector3.one).inverse;
            }
            water.SetMatrixArray("_Burrows", frames);
            water.SetInt("_BurrowCount", math.min(8, Descriptor.burrows.Length));
        }

        void Update()
        {
            if (Descriptor.minorMoon)
            {
                float range = LodSettings.Current.Range(2 * Descriptor.radius) * (patches.Count > 0 ? QuadtreeLod.Linger : 1);
                if (!IsReference && !Descriptor.burnAttitude.HasValue && transform.InverseTransformPoint(Camera.main.transform.position).sqrMagnitude > range * range)
                {
                    if (patches.Count > 0) Clear();
                    return;
                }
                if (terrain == null) BuildSurface(Descriptor);
            }
            if (terrain == null) return;
            if (Descriptor.kind == BodyKind.Gas)
            {
                terrain.SetFloat("_Haze", IsReference ? math.smoothstep(0.95f, 0.6f, Vector3.Distance(Camera.main.transform.position, transform.position) / Descriptor.soiRadius) : 0);
                return;
            }
            if (tier != LodSettings.Tier)
            {
                // a new quality level changes patch resolution, so start again from the roots
                Clear();
                tier = LodSettings.Tier;
                lod = LodSettings.Current;
                maxDepth = QuadtreeLod.MaxDepth(Descriptor.radius, lod.quads, lod.finestQuad);
                if (sea != null)
                {
                    if (sea.sharedMesh != null) Destroy(sea.sharedMesh);
                    // Keep even the lowest-detail sea within centimetres of the shoreline and excavated crater floors.
                    sea.sharedMesh = Shapes.Sphere(Descriptor.SeaRadius, math.max(lod.waterQuads, (int)math.ceil(math.sqrt(Descriptor.SeaRadius / 0.08f))));
                }
            }

            float3 camera = transform.InverseTransformPoint(Camera.main.transform.position);
            // The scene's light and haze belong to the body the player is in the frame of. They are
            // eased out well before that frame is left, so crossing the boundary shows nothing.
            terrain.SetFloat("_Haze", IsReference ? math.smoothstep(0.95f, 0.6f, math.length(camera) / Descriptor.soiRadius) : 0f);
            // the clock blasts are timed by: molten rock cools as it runs on
            terrain.SetFloat("_Clock", Time.time);
            terrain.SetFloat("_Blight", Descriptor.blight);
            QuadtreeLod.Select(camera, Descriptor.radius, maxDepth, lod.splitFactor, isReady, draw, wanted, shown, showing);
            (shown, showing) = (showing, shown);
            drawSet.Clear();
            drawSet.UnionWith(draw);
            wantedSet.Clear();
            wantedSet.UnionWith(wanted);

            // A finale replay can cut straight to the engines before the first terrain jobs finish.
            if (Descriptor.burnAttitude.HasValue)
                for (int face = 0; face < CubeSphere.Faces; face++)
                {
                    var root = new NodeId(face, 0, 0, 0);
                    if (!patches.ContainsKey(root)) patches[root] = Build(root);
                }

            // finish builds within the frame budget, drop patches nobody wants, show the drawn set
            int budget = lod.buildsPerFrame, inFlight = 0;
            scratch.Clear();
            foreach (var pair in patches)
            {
                var patch = pair.Value;
                if (!wantedSet.Contains(pair.Key))
                {
                    scratch.Add(pair.Key);
                    continue;
                }
                if (patch.building && (Descriptor.burnAttitude.HasValue && pair.Key.depth == 0 || patch.job.IsCompleted && budget-- > 0))
                {
                    patch.job.Complete();
                    Mesh.ApplyAndDisposeWritableMeshData(patch.data, patch.mesh, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                    patch.mesh.bounds = patch.mesh.GetSubMesh(0).bounds;
                    patch.building = false;
                    patch.ready = true;
                }
                if (patch.stale && !patch.building) Schedule(patch, pair.Key);
                if (patch.building) inFlight++;
                patch.renderer.enabled = patch.ready && drawSet.Contains(pair.Key);
            }
            foreach (var id in scratch)
            {
                Release(patches[id]);
                patches.Remove(id);
            }

            // start the nearest missing patches
            scratch.Clear();
            foreach (var id in wanted)
                if (!patches.ContainsKey(id))
                    scratch.Add(id);
            scratch.Sort((a, b) => math.distancesq(a.Centre * Descriptor.radius, camera).CompareTo(math.distancesq(b.Centre * Descriptor.radius, camera)));
            for (int i = 0; i < scratch.Count && inFlight < lod.buildsPerFrame * 4; i++, inFlight++)
                patches[scratch[i]] = Build(scratch[i]);
        }

        Patch Build(NodeId id)
        {
            var mesh = new Mesh();
            var patch = new Patch { mesh = mesh, renderer = Shapes.Part(transform, "Patch", mesh, terrain, Vector3.zero, Vector3.one).GetComponent<MeshRenderer>() };
            Schedule(patch, id);
            return patch;
        }

        // Starts a patch's mesh building, for the first time or again after the ground has changed.
        // Until the new one is ready the old one stays on show.
        void Schedule(Patch patch, NodeId id)
        {
            patch.data = Mesh.AllocateWritableMeshData(1);
            patch.job = new PatchMeshJob
            {
                face = id.face, quads = lod.quads, uvMin = id.UvMin, uvSize = id.UvSize, radius = Descriptor.radius,
                skirt = 2f * QuadtreeLod.NodeSize(Descriptor.radius, id.depth) / lod.quads, terrain = Descriptor.terrain, mesh = patch.data[0],
                volcanoes = new NativeArray<Volcano>(Array.FindAll(Descriptor.volcanoes, volcano => Reaches(id, volcano.direction, 1.15f * volcano.radius)), Allocator.Persistent),
                blasts = new NativeArray<Blast>(Array.FindAll(Descriptor.blasts, blast => Reaches(id, blast.crater.xyz, TerrainNoise.Reach(blast))), Allocator.Persistent),
            }.Schedule();
            patch.building = true;
            patch.stale = false;
        }

        // Whether something that shows this many metres from where it is comes within a patch.
        bool Reaches(NodeId id, float3 direction, float reach) =>
            math.distance(id.Centre, direction) * Descriptor.radius < QuadtreeLod.NodeSize(Descriptor.radius, id.depth) + reach;

        // Blows a crater of this size in the ground at a point given in the body's own frame, and
        // takes whatever grew there with it.
        public bool Dig(float3 point, float size) => Remake(body => body.Dig(point, size, Time.time));

        public bool DigRecoveryHole(float3 point)
        {
            float3 up = math.normalize(point);
            const float size = 8;
            if (!Descriptor.CanDig(up, size)) return false;
            float floor = Descriptor.GroundRadius(up);
            if (floor > Descriptor.SeaRadius + 1)
                foreach (var mark in Descriptor.blasts)
                    if (mark.scar == Scar.Char && mark.crater.w == size && math.distancesq(mark.crater.xyz, up) < 1e-12f) return true;
            // Give the entire bowl a dry rim, including on a steep coast.
            if (Descriptor.SeaRadius > 0) Tunnel(up * math.max(floor, Descriptor.SeaRadius + 6), size);
            return Remake(body => body.Dig(up, size, Time.time, rubble: true));
        }

        // Levels a pad of this radius to land on, at the height the ground has at a point given in
        // the body's own frame.
        public void Tunnel(float3 point, float size) => Remake(body => body.Tunnel(point, size));

        public void Level(float3 point, float size) => Remake(body => body.Level(point, size));

        // Lets a blast change the ground, then rebuilds the patches it shows on and clears what grew there.
        bool Remake(Action<BodyDescriptor> blast)
        {
            var before = Descriptor.blasts;
            blast(Descriptor);
            if (Descriptor.blasts == before) return false;
            var after = Descriptor.blasts;
            if (before.Length == after.Length)
            {
                int removed = 0;
                while (removed < before.Length - 1 && before[removed].Equals(after[removed])) removed++;
                RefreshGround(before[removed], false);
            }
            RefreshGround(after[^1], true);
            return true;
        }

        public void RestoreGround(Blast[] marks)
        {
            if (marks == null) return;
            var old = Descriptor.blasts;
            Descriptor.blasts = marks;
            Descriptor.craters = Array.ConvertAll(marks, mark => mark.crater);
            foreach (var mark in old) if (Array.IndexOf(marks, mark) < 0) RefreshGround(mark, false);
            foreach (var mark in marks) if (Array.IndexOf(old, mark) < 0) RefreshGround(mark, true);
        }

        void RefreshGround(Blast left, bool damage)
        {
            foreach (var pair in patches)
                if (Reaches(pair.Key, left.crater.xyz, TerrainNoise.Reach(left)))
                    pair.Value.stale = true;
            if (TryGetComponent(out Scatter scatter)) scatter.Clear(left, damage);
            GroundChanged?.Invoke(left);
        }

        void Release(Patch patch)
        {
            if (patch.building)
            {
                patch.job.Complete();
                patch.data.Dispose();
            }
            Destroy(patch.mesh);
            Destroy(patch.renderer.gameObject);
        }

        void Clear()
        {
            foreach (var patch in patches.Values) Release(patch);
            patches.Clear();
            shown.Clear();
        }

        void OnDestroy() => Clear();
    }
}
