using System.Collections;
using System.IO;
using System.Linq;
using Infinigame.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Infinigame.Tests
{
    public partial class PlayTests
    {
        IEnumerator ReworkShot(string name)
        {
            yield return null;
            // Camera choreography runs after this batch-mode coroutine.
            if (game.Fall.active) game.Frontier.SendMessage("LateUpdate");
            var camera = Camera.main;
            int width = DeviceControls.Touch ? Screen.width : 1280, height = DeviceControls.Touch ? Screen.height : 800;
            var target = new RenderTexture(width, height, 24);
            camera.targetTexture = target;
            // Overlay canvases do not render into a camera texture, so temporarily attach the visor.
            var visor = GameObject.Find("Suit glass").GetComponent<Canvas>();
            var visorMode = visor.renderMode;
            if (visorMode != RenderMode.WorldSpace) visor.renderMode = RenderMode.ScreenSpaceCamera;
            visor.worldCamera = camera;
            visor.planeDistance = game.Fall.active ? Mathf.Max(100, Mathf.NextPowerOfTwo((int)(camera.transform.position.magnitude * 0.02f))) : camera.nearClipPlane + 0.01f;
            var touch = GameObject.Find("Touch controls").GetComponent<Canvas>();
            touch.renderMode = RenderMode.ScreenSpaceCamera; touch.worldCamera = camera; touch.planeDistance = visor.planeDistance;
            var startup = GameObject.Find("Loading")?.GetComponent<Canvas>();
            var loadingMode = startup != null ? startup.renderMode : RenderMode.ScreenSpaceOverlay;
            if (startup != null && loadingMode == RenderMode.ScreenSpaceOverlay)
            {
                startup.renderMode = RenderMode.ScreenSpaceCamera;
                startup.worldCamera = camera;
                startup.planeDistance = visor.planeDistance;
            }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            Directory.CreateDirectory("Logs/Screenshots");
            File.WriteAllBytes("Logs/Screenshots/" + name + ".png", picture.EncodeToPNG());
            RenderTexture.active = null; camera.targetTexture = null; visor.renderMode = visorMode; touch.renderMode = RenderMode.ScreenSpaceOverlay;
            if (startup != null) startup.renderMode = loadingMode;
            Object.Destroy(target); Object.Destroy(picture);
        }

        [UnityTest]
        public IEnumerator ReworkOpeningBootsInArmourAndPunchesOut()
        {
            game.Jump(0);
            yield return null;
            Assert.IsTrue(Player.Has(Gear.Suit)); Assert.IsFalse(Player.Powered);
            Assert.IsTrue(GameObject.Find("Ship").transform.Find("Exterior").gameObject.activeInHierarchy);
            Assert.Less(math.distance(math.normalize(Player.ship.position), math.normalize(Player.Position)), 0.001f);
            Assert.IsFalse(Player.captive || Player.NearShip || Player.CanRecall);
            Assert.AreEqual(3, Player.energy, 0.01f);
            Assert.AreEqual("Emergency fists", Player.Weapon.name);
            yield return ReworkShot("111-emergency-hud");
            for (int i = 0; i < Game.Digs; i++) yield return Press(new Controls { fire = true });
            Assert.AreEqual(1, game.Stage);
            Assert.Less(math.distance(Player.Position, game.Hermit.Position), 25);
            Assert.IsNotNull(GameObject.Find("Recovery companion/Hermit"));
            float3 locked = Player.walker.position, facing = Player.walker.forward;
            yield return Press(new Controls { talk = true, move = Vector2.up, look = new Vector2(80, 20) });
            Assert.IsFalse(game.Hermit.Talking, "The recovery briefing is inline and cannot be skipped");
            Assert.Less(math.distance(locked, Player.walker.position), 0.5f);
            Assert.Less(math.distance(facing, Player.walker.forward), 0.01f);
            yield return Until(() => game.Tutorial.PointingAtShip, 35);
            yield return Press(new Controls { look = new Vector2(60, 0) });
            yield return Until(() => game.Tutorial.Hint.Contains("WALK A FEW STEPS"), 35);
            int steps = game.Sounds.Footsteps;
            input = new Controls { move = Vector2.up };
            yield return Until(() => game.Sounds.Footsteps >= steps + 2);
            Assert.AreEqual(4, game.Tutorial.Phase);
            input = new Controls { move = Vector2.down };
            yield return Until(() => game.Tutorial.Phase == 5);
            Assert.AreEqual(steps + 3, game.Sounds.Footsteps);
            input = default;
            yield return Until(() => game.Battle.Foes.Exists(foe => foe.kind == FoeKind.Sentry));
            Assert.AreEqual(1, game.Battle.Foes.Count);
            var fighter = game.Battle.Foes[0]; fighter.health = 0; game.Battle.Foes[0] = fighter;
            yield return null; yield return null;
            Assert.AreEqual(2, game.Stage);
            Assert.IsFalse(Player.Powered);
        }

        [UnityTest]
        public IEnumerator ReworkBurrowHasOnlyStalkersAndCoreRestoresTheBeam()
        {
            game.Jump(2);
            yield return null;
            Player.walker.position = game.Outpost.Place(game.Outpost.Rooms.entrance);
            Player.walker.forward = math.normalize(Walker.Project(game.Outpost.Core - Player.Position, math.normalize(Player.Position)));
            Player.health = 10000;
            yield return Seconds(1);
            Assert.Less(game.Outpost.Rooms.core.y, -5);
            Assert.IsTrue(Body.Dry(game.Outpost.Core));
            Assert.IsFalse(game.Outpost.Use());
            Assert.IsNull(GameObject.Find("Control terminal"));
            Assert.AreEqual(1, game.Battle.Foes.Count(foe => foe.kind == FoeKind.Sentry));
            Assert.IsTrue(game.Battle.Foes.Where(foe => foe.kind == FoeKind.Sentry).All(foe => foe.caste == MotileCaste.Stalker));
            yield return ReworkShot("112-burrow-entrance");
            Assert.IsFalse(game.Outpost.Rooms.walls.Last().broken, "The burrow starts sealed");
            for (int i = 0; i < 16 && !game.Outpost.Rooms.walls.Last().broken; i++)
            {
                yield return Press(new Controls { fire = true });
                yield return Seconds(0.6f);
            }
            Assert.IsTrue(game.Outpost.Rooms.walls.Last().broken, "Emergency fists must open the entrance");
            float3 entrance = Player.Position;
            input = new Controls { move = Vector2.up };
            yield return Seconds(3);
            input = default;
            Assert.Greater(math.distance(entrance, Player.Position), 10, "The descending entrance is walkable");
            Assert.IsFalse(Player.walker.swimming);
            yield return ReworkShot("113-burrow-interior");
            game.Award(FoeKind.Mind);
            Player.walker.position = game.Outpost.Prize;
            yield return Press(new Controls { interact = true });
            yield return EscapeAndBuild(Campaign.FirstBurrow);
            Assert.AreEqual(3, game.Stage);
            Assert.IsTrue(Player.Has(Gear.Beams)); Assert.IsFalse(Player.Has(Gear.Thrusters));
            while (game.Levelling) yield return ConfirmLevel();
            Assert.Greater(Player.energy, 90);
            game.Jump(Campaign.Citadel); Player.flying = false;
            yield return Press(new Controls { select = 5 });
            Assert.IsTrue(Player.Weapon.sweep);
            input.fire = true;
            yield return Until(() => Object.FindObjectsByType<LineRenderer>().Any(line => line.name == "Hemisphere ray" && line.enabled));
            input = default;
            yield return ReworkShot("114-hemisphere-lasers");
        }

        [UnityTest]
        public IEnumerator ReworkFactoryAndOrbitRecoveryArePlayable()
        {
            game.Jump(Campaign.Recovery);
            float air = Body.radius * Shapes.AirTop(Body);
            Assert.That(math.length(Player.ship.position) - air, Is.InRange(0.1f, 6f));
            var yard = game.Colonies.Single(colony => colony.world == Home && colony.region == 2);
            Assert.IsFalse(game.Frontier.State(Home, 2).shipyard);
            var up = math.normalize(yard.site);
            Stand(math.normalize(yard.site + World(up) * 25), World(up));
            Assert.IsTrue(Player.captive); Assert.IsFalse(Player.Has(Gear.Ship));
            Assert.Greater(math.length(Player.ship.position), Body.radius * Shapes.AirTop(Body));
            Assert.Less(math.length(Player.ship.position), Body.radius * Shapes.AirTop(Body) + 60);
            float height = Player.Altitude;
            input.jump = true; yield return Seconds(4); input = default;
            Assert.Greater(Player.Altitude, height + 10);
            Player.walker.position = Player.ship.position - up * 3;
            Player.walker.velocity = float3.zero;
            yield return ReworkShot("115-orbital-recovery");
            yield return Press(new Controls { interact = true });
            Assert.IsTrue(Player.flying); Assert.IsTrue(Player.Has(Gear.Ship)); Assert.AreEqual(Campaign.Tower, game.Stage);
            yield return HoverOver(Moon, 20);
            Player.flying = false; Player.walker = Walker.Spawn(Body, math.normalize(Player.ship.position), new float3(0, 0, 1));
            var front = game.Frontier.Local; front.kills = War.RequiredKills(front); front.aliens = 20;
            game.Frontier.BuildFactory(0);
            Assert.IsTrue(front.shipyard);
            front.aliens = 0; front.mindDead = true;
            yield return Seconds(1);
            Assert.IsTrue(front.shipyard);
            Assert.IsNotNull(GameObject.Find("Robodog shipyard"));
            float3 site = game.Colonies.Single(colony => colony.world == Moon).site;
            float3 side = World(math.normalize(site));
            Stand(math.normalize(site + side * 22), -side);
            yield return Seconds(1);
            yield return ReworkShot("116-factory-war");
        }

        [UnityTest]
        public IEnumerator ReworkFactoryLeavesRoomAndMarksTheUnownedShip()
        {
            game.Jump(Campaign.ThirdBurrow);
            float3 site = Campaign.Site(Solar.Descriptor, Campaign.ThirdBurrow);
            Stand(math.normalize(site * Body.radius + World(site) * 90), World(site));
            var front = game.Frontier.Local; front.kills = War.RequiredKills(front);
            game.Frontier.BuildFactory(0);
            var factory = game.Colonies.Single(colony => colony.world == front.world && colony.region == front.region);
            Assert.Greater(math.distance(Player.Position, factory.site), 8, "A new factory must leave room for the player");
            game.Jump(Campaign.Recovery);
            yield return null;
            var labels = GameObject.Find("HUD").GetComponentsInChildren<UnityEngine.UI.Text>();
            Assert.IsTrue(labels.Any(label => label.text == "YOUR SHIP · IN ORBIT" && label.enabled), "The recovery ship needs a visible marker before ownership");
        }

        [UnityTest]
        public IEnumerator ReworkImpactDriveLaunchesThePoweredSuit()
        {
            game.Jump(3);
            Player.walker = Walker.Spawn(Body, Campaign.Site(Solar.Descriptor, 0), new float3(0, 0, 1));
            yield return null;
            float3 start = Player.Position;
            yield return Press(new Controls { select = 1, fire = true });
            Assert.IsFalse(Player.walker.grounded, "An impact punch must actually leave the ground");
            yield return Seconds(0.25f);
            Assert.Greater(math.distance(start, Player.Position), 0.5f);
            Assert.Less(math.length(Player.Velocity), 14, "Punches cannot stack unbounded speed");
        }

        [UnityTest]
        public IEnumerator ReworkVoiceUsesBoundedStateAndNeverARealMicrophone()
        {
            game.Jump(5);
            game.GetComponent<VoiceInput>().Toggle();
            Assert.Zero(asked, "A disconnected robot must not open the microphone");
            Oracle.Voice = 0;
            for (int i = 0; i < 8; i++) game.Talk.Add(new string((char)(65 + i), 300));
            game.Write();
            VoiceInput.Capture = mic =>
            {
                Assert.IsTrue(game.Hermit.Talking);
                mic.Preview("How much");
                Assert.AreEqual("How much", game.Hermit.Draft);
                mic.Submit("How much power do I have?");
            };
            game.GetComponent<VoiceInput>().Toggle();
            yield return null;
            Assert.AreEqual(1, asked);
            StringAssert.Contains("System state (JSON", lastPrompt);
            StringAssert.Contains("\"power\"", lastPrompt);
            Assert.Less(lastPrompt.Length, 6500);
            Assert.LessOrEqual(lastPersona.Length, 4000);
            Assert.AreEqual(6, game.Talk.Count);
            Assert.IsTrue(game.Talk.TrueForAll(line => line.Length <= 240));
            Assert.AreEqual("How much power do I have?", game.Talk[4]);
            yield return Press(new Controls { menu = true });
            game.Battle.Foes.Clear();
            float3 eye = (float3)Camera.main.transform.position + Solar.Anchor;
            game.Battle.Add(FoeKind.Sentry, eye + (float3)Camera.main.transform.forward * 12);
            game.Scanner.Scan(); yield return null;
            StringAssert.Contains("Stalker", game.Scanner.Subject);
        }

        [UnityTest]
        public IEnumerator NeptuneRevealsItsShieldOnAnEarlyVisit()
        {
            game.Jump(Campaign.Buried);
            yield return null;
            var shield = Solar.Bodies[game.Fall.world].transform.Find("Planetary shield");
            Assert.IsNotNull(shield, "The minds already protect Neptune when the player wakes up");
            Assert.IsFalse(shield.gameObject.activeInHierarchy);

            game.Jump(Campaign.Tower);
            var neptune = Solar.Bodies[game.Fall.world];
            float radius = neptune.Descriptor.radius;
            yield return HoverOver(game.Fall.world, 2 * radius);
            Assert.AreEqual("Neptune", Body.name);
            float3 from = Sunward;
            Player.ship.rotation = quaternion.LookRotationSafe(-from, World(from));
            HoverAt(from * (3 * radius));
            yield return null;
            yield return ReworkShot("neptune-near");
            shield = neptune.transform.Find("Planetary shield");
            var membrane = shield.Find("Membrane").GetComponent<MeshRenderer>();
            Assert.IsTrue(membrane.gameObject.activeInHierarchy);
            Assert.AreEqual(1, membrane.sharedMaterial.GetFloat("_Visibility"));
            var mind = shield.Find("Surface mind");
            Assert.IsTrue(mind.gameObject.activeInHierarchy);
            float size = mind.localScale.x;
            Assert.IsTrue(game.Outpost.Shield.admitsExit);

            HoverAt(from * (5.5f * radius));
            yield return null;
            yield return null;
            Assert.That(membrane.sharedMaterial.GetFloat("_Visibility"), Is.InRange(0.01f, 0.99f));
            Assert.That(mind.localScale.x, Is.InRange(0.01f, size - 0.01f));

            HoverAt(from * (10 * radius));
            yield return null;
            yield return ReworkShot("neptune-distant");
            Assert.IsFalse(shield.gameObject.activeInHierarchy, "Only Neptune's blue cloud tops should show from afar");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ReworkMoonfallConsumesTheSystemAndArrivesElsewhere()
        {
            game.Jump(Campaign.Won);
            var target = Solar.Bodies[game.Fall.world];
            Assert.AreEqual("Neptune", target.name);
            var shield = target.transform.Find("Planetary shield");
            Assert.IsNotNull(shield);
            var membrane = shield.Find("Membrane").GetComponent<MeshRenderer>();
            Assert.Greater(membrane.bounds.extents.x, target.Descriptor.radius);
            var minds = shield.Cast<Transform>().Where(part => part.name == "Surface mind").ToArray();
            Assert.GreaterOrEqual(minds.Length, 20);
            foreach (var axis in new[] { Vector3.up, Vector3.forward, Vector3.right, Vector3.down, Vector3.back, Vector3.left })
                Assert.GreaterOrEqual(minds.Count(part => Vector3.Dot(axis, part.localPosition.normalized) > 0.5f), 3);
            StringAssert.Contains(target.name, game.Hermit.Briefing);
            uint seed = game.Seed; int depth = game.Depth;
            game.Frontier.Launch();
            yield return Seconds(0.5f);
            yield return ReworkShot("moon-launch");
            Vector3 OnScreen(int body) => Camera.main.WorldToViewportPoint(Solar.ToReference(body) - Solar.Anchor);
            var moon = OnScreen(game.Fall.moon);
            var planet = OnScreen(game.Fall.world);
            foreach (var point in new[] { moon, planet })
            {
                Assert.Greater(point.z, 0);
                Assert.That(point.x, Is.InRange(0.05f, 0.95f));
                Assert.That(point.y, Is.InRange(0.05f, 0.95f));
            }
            while (Solar.Clock < game.Fall.began + game.Fall.duration - 3.5) yield return null;
            yield return ReworkShot("moon-shield");
            Assert.IsTrue(shield.gameObject.activeInHierarchy);
            var camera = Camera.main;
            planet = OnScreen(game.Fall.world);
            Vector3 limb = camera.WorldToViewportPoint(target.transform.position + camera.transform.up * target.Descriptor.radius);
            Assert.Greater(limb.y - planet.y, 0.065f, "Allow time to recognise individual surface minds from the cockpit");
            Assert.That(planet.x, Is.InRange(0.15f, 0.85f));
            while (Solar.Clock < game.Fall.began + game.Fall.duration - 1) yield return null;
            yield return ReworkShot("moon-approach");
            Assert.IsTrue(Player.Seated && Player.Cockpit.gameObject.activeInHierarchy, "Moon follow keeps the pilot at the windscreen");
            while (!game.Frontier.Collapsing) yield return null;
            Assert.IsTrue(Solar.Bodies[game.Fall.world].gameObject.activeSelf, "The flash starts on the still-visible planet");
            Assert.IsFalse(shield != null && shield.gameObject.activeInHierarchy, "The moon breaks the planetary shield at impact");
            yield return ReworkShot("moon-contact");
            Assert.AreEqual(1, Solar.Bodies[Home].transform.localScale.x, 0.0001f, "The impact shot still shows the system at its normal scale");
            yield return Until(() => !Solar.Bodies[game.Fall.world].gameObject.activeSelf, 2);
            Assert.IsTrue(game.Frontier.Collapsing);
            Assert.IsTrue(GameObject.Find("HUD").GetComponent<Canvas>().enabled, "The ending keeps its phase captions visible");
            Assert.IsFalse(Solar.Bodies[game.Fall.moon].gameObject.activeSelf);
            Assert.IsFalse(Solar.Bodies[game.Fall.world].gameObject.activeSelf);
            for (float t = 0; t < 1.2f; t += Mathf.Min(Time.deltaTime, 0.1f)) yield return null;
            yield return ReworkShot("moon-impact");
            Assert.AreEqual(Solar.Descriptor.bodies[game.Fall.world].radius,
                math.distance((float3)GameObject.Find("Moon impact").transform.position, Solar.ToReference(game.Fall.world) - Solar.Anchor), 1);
            Assert.IsNotNull(GameObject.Find("Rising fire cloud"));
            Assert.GreaterOrEqual(GameObject.Find("Impact ejecta").transform.childCount, 64);
            int satellite = System.Array.FindIndex(Solar.Descriptor.bodies, body => body.orbit.parent > 0 && Solar.Descriptor.bodies[body.orbit.parent].kind == BodyKind.Gas);
            Assert.AreEqual(Solar.Bodies[Solar.Descriptor.bodies[satellite].orbit.parent].transform.localScale.x, Solar.Bodies[satellite].transform.localScale.x, 0.0001f);
            yield return Until(() => game.Frontier.Ending.Contains("SYSTEM CONSUMPTION"));
            yield return ReworkShot("117-singularity");
            yield return Until(() => game.Frontier.Ending.Contains("SHIP IN FREE FALL"));
            Assert.IsTrue(game.Frontier.Ending.Contains("SHIP IN FREE FALL"));
            float started = Time.realtimeSinceStartup;
            yield return Until(() => game.Frontier.Whiteout > 0);
            Assert.Less(Time.realtimeSinceStartup - started, 5, "The ship follows the last planet through the horizon within five seconds");
            Assert.IsTrue(Solar.Bodies.All(body => !body.gameObject.activeSelf), "Consumed worlds must stop streaming terrain");
            Assert.Less(math.distance(Player.ship.position, Solar.ToReference(game.Fall.world)), 1);
            for (float waited = 0; game.Frontier.Whiteout < 0.95f && waited < 45; waited += Time.unscaledDeltaTime) yield return null;
            Assert.GreaterOrEqual(game.Frontier.Whiteout, 0.95f);
            Assert.AreEqual("WHITE HOLE · ATTEMPTING EXIT VECTOR", game.Frontier.Ending);
            yield return ReworkShot("118-whiteout");
            for (float t = 0; game.Depth == depth && t < 15; t += Time.unscaledDeltaTime) yield return null;
            Assert.AreEqual(depth + 1, game.Depth); Assert.AreEqual(seed + 1, game.Seed);
            Assert.IsTrue(Solar.Descriptor.generated);
            Assert.IsFalse(game.Frontier.Collapsing);
        }
    }
}
