using System.Collections;
using System.Linq;
using System.Reflection;
using Infinigame.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;

namespace Infinigame.Tests
{
    public partial class PlayTests
    {
#if UNITY_EDITOR
        [UnityTest] public IEnumerator IndexVisorSeparatesInstrumentsAndMovesToWindscreen()
        {
            DeviceControls.SimulateHeadset = true;
            try
            {
                game.Jump(Campaign.Stranger);
                yield return Seconds(0.5f);
                Assert.IsFalse(Camera.main.allowHDR, "Starting SteamVR after the scene loads must disable headset bloom");
                Assert.IsNotNull(game.GetComponent<ForearmConsole>());
                foreach (var fist in Player.fists) Assert.IsFalse(fist.parent.parent.gameObject.activeInHierarchy, "Tracked hands supply the headset forearms");
                var torso = Player.fists[0].parent.parent.parent;
                Assert.IsFalse(torso.Find("Shoulders").gameObject.activeInHierarchy);
                Assert.IsFalse(torso.Find("Collar heat exchangers").gameObject.activeInHierarchy);
                Assert.IsFalse(torso.Find("Power indicators").gameObject.activeSelf);
                Assert.IsFalse(torso.Find("Thruster pack/Thruster light").gameObject.activeSelf);
                var ground = Solar.ReferenceBody;
                Assert.AreEqual(ground.GroundRadius(math.normalizesafe(game.Hermit.Position)), math.length(game.Hermit.Position), 0.12f);
                Assert.Greater(Vector3.Dot(Camera.main.transform.forward, ((Vector3)(game.Hermit.Position - Player.Position)).normalized), 0.8f);
                Canvas.ForceUpdateCanvases();
                var hud = game.GetComponent<Hud>();
                T Field<T>(string name) => (T)typeof(Hud).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hud);
                Rect Project(RectTransform rect)
                {
                    var corners = new Vector3[4];
                    rect.GetWorldCorners(corners);
                    var points = corners.Select(point => Camera.main.WorldToViewportPoint(point)).ToArray();
                    return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
                }
                var weapon = Project(Field<CanvasGroup>("weaponCard").GetComponent<RectTransform>());
                var vitals = Project(GameObject.Find("Helmet instruments/Visor circuit").GetComponent<RectTransform>());
                Assert.That(vitals.xMin, Is.InRange(0f, 0.48f), $"Gauges {vitals}");
                Assert.That(vitals.yMin, Is.InRange(0f, 0.48f), $"Gauges {vitals}");
                Assert.Greater(vitals.width, 0.06f);
                var lesson = Project(Field<UnityEngine.UI.Text>("lesson").rectTransform);
                Assert.IsFalse(weapon.Overlaps(vitals) || lesson.Overlaps(vitals) || weapon.Overlaps(lesson), $"Weapon {weapon}, gauges {vitals}, tutorial {lesson}");
                Assert.IsFalse(Field<UnityEngine.UI.Image>("reticle").enabled);
                Assert.Greater(math.length(game.Hermit.Position), ground.SeaRadius);
                yield return Seconds(4f);
                yield return ReworkShot("index-suit-hud");
                game.Jump(Campaign.Citadel);
                Player.flying = true; yield return null; yield return null;
                Assert.IsTrue(Field<CanvasGroup>("run").transform.IsChildOf(Player.Cockpit.transform));
                Assert.IsTrue(GameObject.Find("Helmet instruments").transform.IsChildOf(Player.Cockpit.transform));
                Assert.IsFalse(Field<UnityEngine.UI.Image>("reticle").enabled);
                Assert.IsNotNull(Player.Cockpit.transform.Find("Windscreen gunsight"));
                yield return ReworkShot("index-windscreen");
            }
            finally { DeviceControls.SimulateHeadset = false; }
        }
        [UnityTest] public IEnumerator IndexWatchCanBeReadOnOutsideOfLeftForearm()
        {
            DeviceControls.SimulateHeadset = true;
            ForearmConsole console = null;
            try
            {
                game.Jump(Campaign.ThirdBurrow);
                float3 land = Body.FindLanding(244);
                Stand(land, World(land));
                yield return Seconds(0.6f);
                var eye = Camera.main.transform;
                console = game.GetComponent<ForearmConsole>();
                console.enabled = false; // Supply a raised Index pose for the capture.
                var hand = eye.TransformPoint(0.20f, -0.03f, 0.6f);
                var wrist = Quaternion.AngleAxis(-90, eye.forward) * eye.rotation * Quaternion.LookRotation(new Vector3(0.26f, 1, 0), Vector3.back);
                Assert.AreEqual(new Vector3(90, -22, 80), game.FistAngles);
                var grip = wrist * Quaternion.Inverse(Quaternion.Euler(game.FistAngles));
                console.Place(hand, grip);
                var screen = Resources.FindObjectsOfTypeAll<Canvas>().Single(c => c.name == "Forearm console");
                screen.gameObject.SetActive(true); screen.enabled = true;
                var face = screen.GetComponent<RectTransform>();
                Assert.Greater(Vector3.Dot(-face.forward, -eye.forward), 0.98f);
                Assert.Greater(Vector3.Dot(face.up, eye.up), 0.95f);
                var glove = eye.Find("Gauntlets/Left gauntlet");
                var pose = game.GlovePose(0, hand, grip);
                glove.SetPositionAndRotation(pose.position, pose.rotation);
                Assert.IsFalse(glove.GetComponentsInChildren<MeshFilter>().SelectMany(part =>
                    part.sharedMesh.vertices.Select(part.transform.TransformPoint)).Select(face.InverseTransformPoint)
                    .Any(vertex => Mathf.Abs(vertex.z) < 5 && face.rect.Contains(vertex)), "The viewing surface must clear the knuckles");
                var sleeve = face.Find("Forearm pressure sleeve");
                Assert.IsNotNull(sleeve, "The mount must connect to the gauntlet across the clearance below the face");
                Assert.Greater(Vector3.Dot(sleeve.TransformPoint(Vector3.forward) - pose.position, pose.forward), -0.25f);
                Assert.Less(Vector3.Dot(sleeve.TransformPoint(Vector3.back) - pose.position, pose.forward), -game.WristFit.x * 0.01f);
                Vector3 map = face.Find("MAP").position;
                Assert.IsTrue(console.Point(new Ray(map - face.forward, face.forward), out _));
                console.Refresh();
                yield return Seconds(0.3f);
                var instruments = GameObject.Find("Helmet instruments").GetComponent<CanvasGroup>();
                Assert.Less(instruments.alpha, 0.01f, "Reading the watch clears the visor gauges from its buttons");
                yield return ReworkShot("revision2-wrist-console");
                console.ClearContact(); screen.enabled = false;
                yield return Seconds(0.3f);
                Assert.Greater(instruments.alpha, 0.95f, "Lowering the watch restores the visor");
            }
            finally
            {
                if (console != null) console.enabled = true;
                DeviceControls.SimulateHeadset = false;
            }
        }
        [UnityTest] public IEnumerator IndexFittingMovesTheGlovesAndWatchIndependently()
        {
            DeviceControls.SimulateHeadset = true;
            try
            {
                yield return Choose(Game.Settings); yield return Pick(Game.HandAlignment);
                Assert.AreEqual(11, game.PalmSetback);
                Assert.AreEqual(new Vector4(25, 11, 0, 90), game.WristFit);
                foreach (var setting in game.Items.Where(item => item.Contains("−"))) StringAssert.Contains(" 0", setting);
                var glove = game.GlovePose(0, Vector3.zero, Quaternion.identity);
                yield return Pick("PALM SETBACK +");
                var moved = game.GlovePose(0, Vector3.zero, Quaternion.identity);
                Assert.AreEqual(0.01f, Vector3.Dot(glove.position - moved.position, glove.forward), 0.0001f);
                yield return Pick("Back"); yield return Pick(Game.WristAlignment);
                foreach (var setting in game.Items.Where(item => item.Contains("−"))) StringAssert.Contains(" 0", setting);
                var wrist = game.GetComponent<ForearmConsole>();
                wrist.Place(Vector3.zero, Quaternion.identity);
                var screen = Resources.FindObjectsOfTypeAll<Canvas>().Single(c => c.name == "Forearm console").transform;
                Vector3 start = screen.position, face = -screen.forward;
                var sleeve = screen.Find("Forearm pressure sleeve");
                Vector3 join = sleeve.TransformPoint(Vector3.forward);
                Assert.Greater(Vector3.Dot(face, moved.up), 0.99f);
                yield return Pick("TOWARDS ELBOW +"); yield return Pick("FACE HEIGHT +"); yield return Pick("AROUND FOREARM +");
                wrist.Place(Vector3.zero, Quaternion.identity);
                Assert.Greater(Vector3.Distance(start, screen.position), 0.01f);
                Assert.AreEqual(5, Vector3.Angle(face, -screen.forward), 0.05f);
                Assert.Less(Vector3.Distance(join, sleeve.TransformPoint(Vector3.forward)), 0.001f);
                Assert.AreEqual(moved.position, game.GlovePose(0, Vector3.zero, Quaternion.identity).position);
                yield return Pick("Reset wrist display");
                wrist.Place(Vector3.zero, Quaternion.identity);
                Assert.Less(Vector3.Distance(start, screen.position), 0.0001f);
            }
            finally { DeviceControls.SimulateHeadset = false; }
        }

#endif
        [UnityTest] public IEnumerator WildlifeCanBeHitOnceWithoutBleeding()
        {
            game.Jump(Campaign.SecondBurrow);
            int depth = QuadtreeLod.DepthFor(Body.radius, Wildlife.CellSize(Creature.Grazer));
            Troop herd = default;
            for (int cell = 0; herd.count < 3; cell++)
                Wildlife.Find(Body, Creature.Grazer, new NodeId(cell % 6, depth, cell / 6 % (1 << depth), cell / 6 / (1 << depth)), out herd);
            Stand(math.normalize(herd.centre + World(herd.centre) * (16f / Body.radius)), -World(herd.centre));
            var wildlife = Solar.Bodies[Home].GetComponent<Creatures>();
            yield return Until(() => wildlife.Seen.Any(animal => animal.name.Contains("hoofed")));
            var grazer = wildlife.Seen.First(animal => animal.name.Contains("hoofed"));
            var centre = grazer.foot + math.normalizesafe(grazer.foot) * grazer.height * 0.4f;
            Assert.IsTrue(wildlife.Strike(centre, float3.zero));
            Assert.IsFalse(wildlife.Strike(centre, float3.zero));
            Assert.Greater(wildlife.RemainsCount, 0);
            yield return new WaitForSeconds(1);
            Solar.Bodies[Home].Dig(grazer.foot, 22);
            var floor = Body.GroundRadius(math.normalize(grazer.foot));
            Assert.Less(floor, math.length(grazer.foot) - 2);
            yield return new WaitForSeconds(2);
            var kinds = (System.Array)typeof(Creatures).GetField("kinds", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(wildlife);
            var kind = kinds.Cast<object>().Single(k => (Creature)k.GetType().GetField("creature").GetValue(k) == Creature.Grazer);
            var bodies = (Instances)kind.GetType().GetField("bodies").GetValue(kind);
            var drawn = (Matrix4x4[])typeof(Instances).GetField("matrices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(bodies);
            Vector3 foot = drawn[bodies.Count - 1].GetColumn(3);
            Assert.AreEqual(floor + grazer.girth * 0.32f, foot.magnitude, 0.1f, "The fallen grazer should settle onto the new crater floor");
        }

        [UnityTest] public IEnumerator WristConstructionReturnsHomeOnlyWhenTheFactoryIsBuilt()
        {
            game.Jump(Campaign.SecondBurrow);
            float3 site = Campaign.Site(Solar.Descriptor, Campaign.SecondBurrow);
            Stand(math.normalize(site * Body.radius + World(site) * 90), World(site));
            yield return null;
            var wrist = game.gameObject.AddComponent<ForearmConsole>(); wrist.game = game; wrist.Init();
            var canvas = GameObject.Find("Forearm console").transform;
            var control = new Controls(); wrist.Activate(0, ref control);
            var build = canvas.Find("BUILD").GetComponentInChildren<UnityEngine.UI.Text>();
            game.Frontier.Local.mindDead = false; game.Frontier.Local.kills = 0;
            wrist.Activate(0, ref control); Assert.AreEqual("BUILD ROBODOG FACTORY", build.text);
            game.Frontier.Local.mindDead = true;
            Assert.IsTrue(game.Frontier.CanBuild(0), game.Frontier.FactoryHint(0));
            wrist.Activate(0, ref control);
            Assert.IsTrue(game.Frontier.Local.factory); Assert.AreEqual("BUILD", build.text);
            Object.Destroy(wrist); yield return null;
        }

        [UnityTest] public IEnumerator IndexMapSticksPanAndZoomWithoutChoosingADestination()
        {
            yield return Press(new Controls { systemView = true });
            int destination = game.MapSelection;
            var controls = game.GetComponent<DeviceControls>();
            input = controls.ReadControllers(new DeviceControls.Controller { axis = new Vector2(1, 0.8f) },
                new DeviceControls.Controller { axis = Vector2.up });
            Assert.IsFalse(input.up || input.down);
            yield return null; input = default; yield return null;
            Assert.Greater(game.MapPan.x, 0); Assert.Greater(game.MapPan.y, 0);
            Assert.Less(game.MapZoom, 1);
            Assert.AreEqual(destination, game.MapSelection);
            yield return ClickText("SUMMARY");
            controls.ReadControllers(default, default);
            Assert.IsTrue(controls.ReadControllers(default, new DeviceControls.Controller { axis = Vector2.down }).down);
        }

        [UnityTest] public IEnumerator LookingAroundLeavesSuitFeetPlantedUntilWalking()
        {
            game.Jump(Campaign.SecondBurrow);
            yield return Press(new Controls { toggleView = true });
            Assert.IsTrue(Player.ThirdPerson);
            var feet = GameObject.Find("Traveller").transform;
            yield return Seconds(0.3f);
            Vector3 heading = feet.forward;
            yield return Press(new Controls { look = new Vector2(65, 0) });
            yield return Seconds(0.4f);
            Assert.Less(Vector3.Angle(heading, feet.forward), 2);
            Assert.Greater(Vector3.Angle(heading, feet.Find("Torso").forward), 30);
            input.move = Vector2.up; yield return Seconds(0.6f); input = default;
            Assert.Greater(Vector3.Angle(heading, feet.forward), 35);
        }

        [UnityTest] public IEnumerator UndergroundRetryOpensWithTwoReachableOverheadHits()
        {
            game.Jump(Campaign.FirstBurrow); Player.flying = false;
            Player.Hurt(10000, "Lost suit"); yield return null;
            yield return Press(new Controls { confirm = true });
            Assert.IsTrue(game.Buried);
            var rubble = GameObject.Find("Burial rubble").transform;
            var up = (Vector3)math.normalizesafe(Player.Position);
            var head = (Vector3)(Player.Position - Solar.Anchor) + up * Walker.EyeHeight;
            var stone = rubble.GetChild(0).GetComponent<MeshFilter>();
            var vertices = stone.sharedMesh.vertices.Select(stone.transform.TransformPoint);
            Assert.IsTrue(vertices.Any(point => Vector3.Dot(point - head, up) > 0 && Vector3.Distance(point, head) < 0.75f),
                "There must be visible rubble within an upward arm swing");
            yield return Press(new Controls { fire = true });
            Assert.AreEqual(1, game.Dug);
            yield return Press(new Controls { fire = true });
            Assert.IsFalse(game.Buried); Assert.AreEqual(Campaign.FirstBurrow, game.Stage);
        }

        [UnityTest] public IEnumerator CapturesCoolingRailImpactOnTheGround()
        {
            game.Jump(Campaign.SecondBurrow);
            float3 up = Body.FindLanding(111);
            float3 forward = World(up);
            Stand(up, forward);
            yield return Seconds(1.5f);
            up = math.normalize(Player.Position + forward * 5);
            game.Effects.Impact(up * Body.GroundRadius(up), up, 1.8f, false);
            yield return Seconds(0.10f);
            yield return ReworkShot("rail-ground-impact");
        }

        [UnityTest] public IEnumerator HemisphereBeamsLeaveTheBackpackSocket()
        {
            game.Jump(Campaign.Citadel); Player.flying = false;
            yield return Press(new Controls { select = 5 });
            input.fire = true;
            yield return Until(() => Object.FindObjectsByType<LineRenderer>().Any(line => line.name == "Hemisphere ray" && line.enabled));
            input = default;
            foreach (var beam in Object.FindObjectsByType<LineRenderer>().Where(line => line.name == "Hemisphere ray"))
                Assert.Less(Vector3.Distance(beam.GetPosition(0), Player.BackpackPort - Solar.Anchor), 0.05f);
        }

        [UnityTest] public IEnumerator IndexControlsOpenFromTheOverviewAndCloseByPointer()
        {
            yield return Press(new Controls { systemView = true });
            yield return ClickText("SUIT ATTRIBUTES");
            var labels = GameObject.Find("HUD").GetComponentsInChildren<UnityEngine.UI.Text>();
            StringAssert.DoesNotContain("→", labels.First(t => t.enabled && t.text.Contains("HIT DAMAGE")).text);
            yield return ClickText("CONTROLS");
            yield return Seconds(0.3f);
            var close = labels.First(t => t.enabled && t.text == "CLOSE CONTROLS ×");
            var point = Camera.main.WorldToScreenPoint(close.rectTransform.TransformPoint(close.rectTransform.rect.center));
            var hud = game.GetComponent<Hud>();
            Assert.IsTrue(hud.HighlightPointer((Vector2)point));
            Assert.AreSame(close.transform, GameObject.Find("VR pointer focus").transform.parent);
            Assert.IsTrue(game.ShowControls, "Hovering keeps the controls open until the trigger clicks");
            Assert.IsFalse(hud.HighlightPointer(null));
            yield return Press(new Controls { click = true, pointer = point });
            Assert.IsFalse(game.ShowControls);
            Assert.IsTrue(Player.SystemView);
        }
        [UnityTest] public IEnumerator IndexChargeRemainsArmedUntilTheBlast()
        {
            game.Jump(Campaign.FirstBurrow); yield return null;
            game.Outpost.Killed(FoeKind.Mind);
            var charge = GameObject.Find("Demolition core");
            Player.walker.position = game.Outpost.Prize;
            yield return null;
            yield return null;
            var labels = Object.FindObjectsByType<UnityEngine.UI.Text>();
            Assert.IsTrue(labels.Any(t => t.text == "Arm burrow demolition"));
            Assert.IsFalse(labels.Any(t => t.text == game.Tutorial.Hint), "The interaction prompt already explains how to arm the charge");
            game.Outpost.ArmDemolition();
            Assert.IsTrue(charge.activeInHierarchy);
            Assert.IsTrue(charge.GetComponentsInChildren<TextMesh>().Any(t => t.text.Contains("ARMED")));
            Assert.IsFalse(game.Outpost.EquipmentReady);
            StringAssert.Contains("beside", game.Wording("factoryDelivery"));
            Player.walker.position = game.Outpost.Core;
            Assert.AreEqual(game.Outpost.Exit, game.Goal);
            Player.walker.position += new float3(40, 0, 0);
            Assert.IsTrue(game.Outpost.ClearOfDemolition);
            Assert.IsNull(game.Goal, "Once clear, the visor should not send you back into the blast");
            var counter = charge.GetComponentsInChildren<TextMesh>().Single(t => t.text.Contains("ARMED"));
            StringAssert.Contains("15 s", counter.text);
            Solar.RestoreClock(Solar.Clock + 14.5);
            game.Outpost.Tick();
            StringAssert.Contains("1 s", counter.text);
            var handle = charge.transform.Find("Arming lever");
            Assert.IsNotNull(handle);
            Assert.Greater(Quaternion.Angle(Quaternion.identity, handle.localRotation), 40);
            Assert.Less(Resources.Load<AudioClip>("Effects/Encounter Countdown 0").length, 0.24f);
        }
        [UnityTest] public IEnumerator RecoveryRobotWaitsBeyondTheExitWhileDialogueIsBeingPrepared()
        {
            var reply = new System.Threading.Tasks.TaskCompletionSource<bool>();
            var rendered = new System.Collections.Concurrent.ConcurrentQueue<string>();
            Speech.Render = (words, directory) => { rendered.Enqueue(words); return null; };
            Oracle.Ask = async (persona, prompt) => { await reply.Task; return prompt; };
            game.Jump(Campaign.Buried);
            Oracle.Voice = 1;
            try
            {
                yield return Until(() => game.PreparingOpening);
                var robot = game.Hermit.Position;
                string greeting = game.Wording("rescue");
                yield return Until(() => rendered.Contains(greeting));
                Assert.IsTrue(game.Buried);
                yield return Press(new Controls { fire = true });
                yield return Press(new Controls { fire = true });
                Assert.AreEqual(Campaign.Stranger, game.Stage);
                float3 ahead = Walker.Project(robot - Player.Position, math.normalize(Player.Position));
                Assert.That(math.dot(ahead, Player.walker.forward), Is.EqualTo(4.5f).Within(0.15f),
                    "The robot should already be at speaking distance in front of the exit");
                var eye = (Vector3)(Player.Position + math.normalize(Player.Position) * Walker.EyeHeight - Solar.Anchor);
                yield return Until(() => Vector3.Distance(Camera.main.transform.position, eye) < 0.15f);
                Assert.Less(Vector3.Distance(Camera.main.transform.position, eye), 0.15f, "The visor reaches the exit with the suit");
                Assert.Less(math.distance(robot, game.Hermit.Position), 0.01f);
                Assert.IsTrue(game.Hermit.Near, "The robot at the rim must be within speaking range");
                for (int i = 0; i <= 4; i++)
                {
                    float3 up = math.normalize(math.lerp(Player.Position, robot, i / 4f));
                    Assert.That(Body.GroundRadius(up), Is.EqualTo(math.length(Player.Position)).Within(0.15f),
                        "The crater rim must leave a clear view of the whole robot");
                }
                yield return Until(() => game.Hermit.Line == greeting);
                Assert.IsFalse(reply.Task.IsCompleted, "Speech starts even if the language model has yet to answer");
                Assert.AreEqual(1, rendered.Count(line => line == greeting));
                reply.SetResult(true);
                Assert.Less(math.distance(robot, game.Hermit.Position), 0.01f, "Speaking must not move the robot");
                yield return Seconds(1.5f); // Let the terrain mesh catch up with the opened crater.
                yield return ReworkShot("recovery-at-the-exit");
            }
            finally { reply.TrySetResult(true); }
        }

        [UnityTest] public IEnumerator MonitorFistsRollAtTheWristAndKeepTheVisorClear()
        {
            game.Jump(Campaign.FirstBurrow);
            yield return new WaitForSeconds(1);
            var torso = Player.fists[0].parent.parent.parent;
            yield return ReworkShot("monitor-fists");
            foreach (var fist in Player.fists)
            {
                Vector3 across = fist.Find("Digit 0").position - fist.Find("Digit 4").position;
                Assert.Greater(Vector3.Dot(across, Camera.main.transform.up), 0.08f,
                    fist.parent.parent.name + " must hold its thumb above the little finger");
            }
            var plates = new[] { torso.Find("Breastplates"), torso.Find("Collar heat exchangers") };
            Assert.IsTrue(plates.All(part => !part.gameObject.activeInHierarchy));
            yield return Press(new Controls { toggleView = true });
            Assert.IsTrue(plates.All(part => part.gameObject.activeInHierarchy));
            yield return Press(new Controls { toggleView = true });
            Assert.IsTrue(plates.All(part => !part.gameObject.activeInHierarchy));
        }

        [UnityTest] public IEnumerator HeldPunchesAlternateTheVisibleSuitArms()
        {
            float3 land = Body.FindLanding(111);
            Stand(land, World(land));
            Player.Wield(Gear.Suit);
            var motion = Player.fists[1].GetComponentInParent<MachineMotion>();
            int previous = -1;
            input.fire = true;
            for (int punch = 0; punch < 4; punch++)
            {
                float last = game.Battle.Fired;
                yield return Until(() => game.Battle.Fired != last);
                yield return null;
                Assert.AreNotEqual(previous, motion.strikingHand, "Two successive punches used the same arm");
                previous = motion.strikingHand;
            }
            input.fire = false;
        }

        [UnityTest] public IEnumerator WristModulesRetractAndDeployDuringAQuickSwap()
        {
            var modules = Player.fists[1].Find("Wrist weapons");
            var beam = modules.Find("Gauntlet beam");
            var rail = modules.Find("Rail gauntlet");
            float original = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 60;
                Player.Wield(Gear.Beams);
                yield return new WaitForSeconds(0.3f);
                var extended = beam.localPosition;
                Player.Wield(Gear.Rail);
                yield return null; yield return null;
                Assert.IsTrue(beam.gameObject.activeInHierarchy && beam.localPosition != extended);
                Assert.IsTrue(rail.gameObject.activeInHierarchy && rail.localPosition != extended);
                Player.Wield(Gear.Beams);
                yield return new WaitForSeconds(0.25f);
                Assert.AreEqual(extended, beam.localPosition);
                Assert.IsFalse(rail.gameObject.activeSelf);
            }
            finally { Time.captureDeltaTime = original; }
        }

        [UnityTest] public IEnumerator TreesStayOnTheFloorOfANewCrater()
        {
            var scatter = Solar.Bodies[Home].GetComponent<Scatter>();
            var seen = new System.Collections.Generic.List<Scannable>();
            float3 up = Body.FindLanding(111);
            Stand(up, World(up));
            yield return Until(() => {
                seen.Clear(); scatter.Collect(Player.Position, seen);
                return seen.Any(s => s.name == "conifer tree");
            });
            var tree = seen.First(s => s.name == "conifer tree");
            up = math.normalize(tree.foot);
            foreach (int radius in new[] { 3, 22, 12 })
            {
                Solar.Bodies[Home].Dig(tree.foot, radius);
                float floor = Body.GroundRadius(up);
                Assert.Less(floor, math.length(tree.foot) - 0.5f);
                seen.Clear(); scatter.Collect(tree.foot, seen);
                tree = seen.Single(s => s.name == "conifer tree" && math.distance(math.normalize(s.foot), up) < 0.00001f);
                Assert.AreEqual(floor - 0.1f, math.length(tree.foot), 0.08f);
            }
            var cave = new Burrow { origin = tree.foot, rotation = quaternion.LookRotationSafe(World(up), up) };
            Solar.Bodies[Home].SealBurrow(cave);
            seen.Clear(); scatter.Collect(tree.foot, seen);
            Assert.IsFalse(seen.Any(plant => cave.ClearsVegetation(plant.foot)), "Clear existing vegetation before carving the tunnel");
            yield return Seconds(0.3f);
            seen.Clear(); scatter.Collect(tree.foot, seen);
            Assert.IsFalse(seen.Any(plant => cave.ClearsVegetation(plant.foot)), "Streaming cannot repopulate the burrow");
        }

        [UnityTest] public IEnumerator SuitWeaponsAimFromDistinctRightWristPorts()
        {
            var sight = game.Battle.transform.Find("Targeting laser").GetComponent<LineRenderer>();
            var wrist = Player.fists[1];
            float3 landing = Body.FindLanding(111);
            Stand(landing, World(landing));
            yield return new WaitForSeconds(1);
            foreach (var gear in new[] { Gear.Beams, Gear.Rail, Gear.BackMissiles })
            {
                Player.Wield(gear);
                yield return new WaitForSeconds(0.5f);
                yield return ReworkShot("right-wrist-" + gear);
                if (gear == Gear.Rail)
                {
                    input.fire = true;
                    yield return new WaitForSeconds(0.7f);
                    yield return ReworkShot("rail-charge-between-the-rails");
                    input.fire = false;
                    yield return new WaitForSeconds(0.6f);
                }
                foreach (var fist in Player.fists)
                    Assert.Greater(Vector3.Dot(fist.up, Camera.main.transform.up), 0.65f, "Both palms should face the ground with " + gear);
                Transform instruments = wrist.Find("Wrist weapons");
                Assert.IsNotNull(instruments);
                var selected = instruments.Cast<Transform>().Single(part => part.gameObject.activeInHierarchy);
                Assert.AreEqual(Player.Weapon.name, selected.name);
                var port = selected.Find("Port");
                Assert.Greater(wrist.InverseTransformPoint(port.position).y, 0.11f, "The aperture should sit above the back of the wrist");
                var screen = Camera.main.WorldToViewportPoint(port.position);
                Assert.That(screen.x, Is.InRange(0f, 1f)); Assert.That(screen.y, Is.InRange(0f, 1f));
                Assert.Greater(screen.z, Camera.main.nearClipPlane);
                Assert.IsTrue(sight.enabled, "Aiming should paint the target before firing " + gear);
                Assert.Less(Vector3.Distance(sight.GetPosition(0), port.position), 0.012f);
                Assert.Greater(Vector3.Distance(sight.GetPosition(1), port.position), 0.1f);
                Assert.Less(Vector3.Distance(game.GetComponent<Arms>().Muzzle(Player.Weapon).position, port.position), 0.012f);
            }
            Player.Wield(Gear.Suit);
            yield return Until(() => !wrist.Find("Wrist weapons").Cast<Transform>().Any(part => part.gameObject.activeInHierarchy));
            yield return null;
            Assert.IsFalse(sight.enabled);
            Assert.IsFalse(wrist.Find("Wrist weapons").Cast<Transform>().Any(part => part.gameObject.activeInHierarchy));
        }

        [UnityTest] public IEnumerator TrackedRightWristCarriesTheMissileSight()
        {
            DeviceControls.SimulateHeadset = true;
            try
            {
                Player.Wield(Gear.BackMissiles);
                yield return new WaitForSeconds(0.25f);
                var port = Camera.main.transform.Find("Gauntlets/Right gauntlet/Wrist weapons/Back missiles/Port");
                Assert.IsNotNull(port);
                Assert.IsTrue(port.gameObject.activeInHierarchy);
                var sight = game.Battle.transform.Find("Targeting laser").GetComponent<LineRenderer>();
                Assert.IsTrue(sight.enabled);
                Assert.Less(Vector3.Distance(sight.GetPosition(0), port.position), 0.012f);
                Assert.Greater(Vector3.Distance(Player.BackpackPort - Solar.Anchor, port.position), 0.25f);
                yield return Press(new Controls { systemView = true });
                Assert.IsFalse(sight.enabled, "The targeting laser should be stowed while reading the map");
            }
            finally { DeviceControls.SimulateHeadset = false; }
        }

        [UnityTest] public IEnumerator HeadsetWeaponsShootAlongTheVisibleBore()
        {
            DeviceControls.SimulateHeadset = true;
            try
            {
                var wrist = Camera.main.transform.Find("Gauntlets/Right gauntlet");
                var sight = game.Battle.transform.Find("Targeting laser").GetComponent<LineRenderer>();
                var shot = game.Battle.transform.Find("Weapon beam").GetComponent<LineRenderer>();
                foreach (var gear in new[] { Gear.BackMissiles, Gear.Beams, Gear.Rail })
                {
                    Player.Wield(gear);
                    yield return new WaitForSeconds(0.2f);
                    wrist.localRotation = Quaternion.Euler(-11, -25, 15);
                    var muzzle = wrist.Find("Wrist weapons/" + Player.Weapon.name + "/Port");
                    void Straight(LineRenderer line)
                    {
                        Assert.IsTrue(line.enabled);
                        Assert.Less(Vector3.Distance(muzzle.position, line.GetPosition(0)), 0.012f);
                        Assert.Less(Vector3.Angle(muzzle.forward, line.GetPosition(1) - line.GetPosition(0)), 0.2f, gear + " must follow the calibrated barrel");
                    }
                    yield return null;
                    Straight(sight);
                    game.Battle.PointWristSight(0.32f);
                    game.Battle.SendMessage("LateUpdate");
                    Straight(sight);
                    Assert.AreEqual(0.32f, Vector3.Distance(sight.GetPosition(0), sight.GetPosition(1)), 0.002f);
                    if (gear == Gear.BackMissiles) continue;
                    var targets = game.Battle.Foes;
                    targets.Clear();
                    targets.Add(new Foe { kind = FoeKind.Base, guardian = true, health = 1000, maximumHealth = 1000, cooldown = 60,
                        position = (float3)(muzzle.position + muzzle.forward * 6) + Solar.Anchor, size = 0.65f });
                    input.fire = true;
                    if (gear == Gear.Rail) yield return Until(() => game.Battle.RailCharge >= 1);
                    else yield return Until(() => shot.enabled);
                    if (gear == Gear.Rail)
                    {
                        var slug = muzzle.parent.Find("Rail charge");
                        Assert.IsTrue(slug.gameObject.activeInHierarchy);
                        Assert.Greater(slug.localScale.z, 0.9f);
                        Assert.IsFalse(shot.enabled, "The charged round stays between the rails until release");
                        Assert.AreEqual(1000, targets[0].health);
                        yield return ReworkShot("vr-wrist-rail-charged");
                        input.fire = false;
                        yield return Until(() => shot.enabled);
                    }
                    Straight(shot);
                    Assert.Less(targets[0].health, 1000, "Damage must land where the wrist is pointing");
                    input.fire = false;
                    yield return null;
                    if (gear == Gear.Rail) Assert.IsFalse(muzzle.parent.Find("Rail charge").gameObject.activeSelf);
                }
            }
            finally { DeviceControls.SimulateHeadset = false; }
        }

        [UnityTest] public IEnumerator HeadsetPackAndFriendlyCombatColours()
        {
            DeviceControls.SimulateHeadset = true;
            try
            {
                Player.Wield(Gear.BackMissiles);
                yield return new WaitForSeconds(0.25f);
                var backpack = Player.fists[1].parent.parent.parent.Find("Thruster pack");
                Assert.IsFalse(backpack.gameObject.activeInHierarchy, "Looking back should never reveal the backpack or its exhaust");
                game.Effects.Flesh(Player.Position, Player.walker.forward, 1, float3.zero);
                Assert.IsFalse(Resources.FindObjectsOfTypeAll<Transform>().Any(part => part.name == "Violet blood"));
                var sight = game.Battle.transform.Find("Targeting laser").GetComponent<LineRenderer>();
                Assert.Greater(sight.sharedMaterial.color.b, sight.sharedMaterial.color.r);
                foreach (var tier in new[] { "Mobile", "Desktop" })
                {
                    var modules = Resources.Load<GameObject>("Models/" + tier + "/Wrist weapons").transform;
                    foreach (Transform module in modules)
                    {
                        var tint = module.Find("Optics").GetComponent<Renderer>().sharedMaterial.color;
                        Assert.Greater(tint.b, tint.r);
                        Assert.Greater(tint.g, tint.r);
                    }
                    var charge = modules.Find("Rail gauntlet/Rail charge");
                    Assert.IsNotNull(charge);
                    Assert.IsFalse(charge.gameObject.activeSelf);
                    var idle = charge.parent.Find("Optics").GetComponent<Renderer>().sharedMaterial.color;
                    Assert.Greater(charge.GetComponent<Renderer>().sharedMaterial.color.grayscale, idle.grayscale * 2);
                    var bounds = charge.GetComponent<MeshFilter>().sharedMesh.bounds;
                    Assert.That(bounds.size.x, Is.InRange(0.001f, 0.051f), "The charge must fit between the two rails");
                    Assert.Greater(bounds.size.z, 0.2f);
                }
            }
            finally { DeviceControls.SimulateHeadset = false; }
        }

        [UnityTest] public IEnumerator IndexOpeningSpeaksUnderRubbleAndUsesPreparedRescue()
        {
            var result = new System.Threading.Tasks.TaskCompletionSource<string>();
            string batch = null;
            Oracle.Ask = (persona, prompt) => { if (batch == null) { batch = prompt; return result.Task; } return System.Threading.Tasks.Task.FromResult(prompt); };
            game.Jump(0);
            Oracle.Voice = 1;
            yield return null;
            StringAssert.Contains("You are alive", game.Hermit.Line);
            StringAssert.Contains("Punch up", game.Hermit.Line);
            StringAssert.Contains("I am your recovery robot", batch);
            yield return Press(new Controls { fire = true });
            Assert.AreEqual(1, game.Dug);
            result.SetResult("```json\n" + batch.Replace("You are alive.", "Your signal holds.").Replace("I am your recovery robot.", "There you are.") + "\n```");
            yield return Until(() => game.Prepared("wake"));
            StringAssert.Contains("Your signal holds.", game.Wording("wake"));
            game.Advance();
            yield return Until(() => game.Hermit.Line.Contains("There you are."));
            StringAssert.Contains("There you are.", game.Hermit.Line);
        }
        [UnityTest] public IEnumerator IndexClaudeOpensItsOwnLoginOrSetupPage()
        {
            string page = null;
            Oracle.Browse = url => page = url;
            var login = Oracle.SignIn(0, 0);
            yield return Finish(login);
            Assert.AreEqual("https://code.claude.com/docs/en/setup", page);
            StringAssert.Contains("INSTALL", login.Result);
            page = null;
            Oracle.Tools[0] = StandIn("claude-browser", "if [ \"$2\" = login ]; then echo 'Open https://claude.com/cai/oauth/authorize?state=test'; else echo '{\"loggedIn\":true}'; fi");
            login = Oracle.SignIn(0, 0);
            yield return Finish(login);
            Assert.AreEqual("https://claude.com/cai/oauth/authorize?state=test", page);
            StringAssert.Contains("SIGNED IN", login.Result);
        }
        [UnityTest] public IEnumerator IndexTriggersConfirmOnceAndStickClickBoosts()
        {
            var devices = game.GetComponent<DeviceControls>();
            Player.flying = false;
            var press = new DeviceControls.Controller { trigger = true };
            var click = devices.ReadControllers(new DeviceControls.Controller { click = true }, default);
            Assert.IsTrue(click.sprint); Assert.IsFalse(click.menu);
            yield return Press(new Controls { menu = true });
            foreach (bool left in new[] { true, false })
            {
                devices.ReadControllers(default, default);
                var selection = devices.ReadControllers(left ? press : default, left ? default : press);
                Assert.IsTrue(selection.confirm);
                Assert.IsFalse(selection.fire || selection.jump);
                Assert.IsFalse(devices.ReadControllers(left ? press : default, left ? default : press).confirm);
            }
            yield return Press(new Controls { menu = true });
            devices.ReadControllers(default, default);
            Player.flying = true;
            var stick = new DeviceControls.Controller { axis = new Vector2(0.6f, 0.8f) };
            var flight = devices.ReadControllers(stick, default);
            Assert.AreEqual(0.6f, flight.roll); Assert.AreEqual(0, flight.look.x); Assert.AreEqual(0, flight.lift); Assert.AreEqual(0.8f, flight.move.y);
            stick.axis = Vector2.up;
            stick.grip = true;
            Assert.IsFalse(devices.ReadControllers(stick, default).sprint);
            stick.trigger = true; stick.grip = false;
            var roll = devices.ReadControllers(stick, new DeviceControls.Controller { axis = Vector2.one });
            Assert.Greater(roll.look.sqrMagnitude, 0); Assert.AreEqual(0, roll.roll); Assert.IsTrue(roll.sprint);
        }
        [UnityTest] public IEnumerator ASingleEscortCrossesWaterAndKeepsItsDistance()
        {
            game.Jump(Campaign.ThirdBurrow);
            var random = new Unity.Mathematics.Random(491u);
            float3 land = math.normalize(Player.Position), sea = land;
            for (int i = 0; i < 512 && Body.GroundRadius(sea) >= Body.SeaRadius - 4; i++) sea = random.NextFloat3Direction();
            Assert.Less(Body.GroundRadius(sea), Body.SeaRadius - 4);
            // Find the shore along this arc and put the player sixty metres out over the water.
            float3 offshore = sea;
            for (int i = 0; i < 20; i++)
            {
                float3 between = math.normalize(land + sea);
                if (Body.GroundRadius(between) > Body.SeaRadius + 0.3f) land = between; else sea = between;
            }
            float3 site = land * Body.GroundRadius(land);
            var heading = math.normalize(Walker.Project(offshore, land));
            float3 destination = math.normalize(site + heading * 60);
            Player.walker.position = destination * (Body.SeaRadius + 2);
            Player.walker.forward = math.normalize(Walker.Project(heading, destination)); Player.walker.velocity = float3.zero;
            var front = game.Frontier.Local;
            front.factory = true; front.dogs = 12;
            game.Colonies.RemoveAll(colony => colony.world == Home && colony.region == front.region);
            game.Colonies.Add(new Colony { world = Home, region = front.region, site = site });
            game.Frontier.CallDogs();
            var step = (System.Action<float>)System.Delegate.CreateDelegate(typeof(System.Action<float>), game.Frontier, "DrawUnits");
            for (int i = 0; i < 360; i++) step(1f / 30);
            var dog = GameObject.Find("Robodog escort").transform;
            float3 at = (float3)dog.position + Solar.Anchor;
            Assert.Less(Body.GroundRadius(math.normalize(at)), Body.SeaRadius);
            Assert.GreaterOrEqual(math.length(at), Body.SeaRadius + 1.8f);
            Assert.That(math.distance(at, Player.Position), Is.InRange(12f, 18f));
            Assert.Less(math.distance(at, game.Frontier.FollowingDog.Value), 0.1f);
            var hud = game.GetComponent<Hud>(); hud.SendMessage("LateUpdate");
            var link = Object.FindObjectsByType<UnityEngine.UI.Text>().Single(t => t.enabled && t.text.StartsWith("ROBODOG  ·  "));
            Assert.IsTrue(link.text.EndsWith(" m"));
            Assert.IsTrue(dog.Find("Torso/Escort jetpack").GetChild(0).GetChild(0).gameObject.activeSelf);
            Assert.IsNull(GameObject.Find("Fleet escort"));
            for (int i = 0; i < 60; i++) step(1f / 30);
            Assert.Less(Vector3.Distance(at, dog.position + (Vector3)Solar.Anchor), 0.75f);
            Player.ship.position = Player.walker.position; Player.flying = true;
            for (int i = 0; i < 120; i++) step(1f / 30);
            yield return null;
            Assert.IsNull(GameObject.Find("Robodog escort"));
            Assert.IsNull(game.Frontier.FollowingDog);
            Assert.IsNull(GameObject.Find("Fleet escort"), "Earth factories cannot launch ships");
            Player.flying = false;
            for (int i = 0; i < 120; i++) step(1f / 30);
            yield return null;
            Assert.IsNotNull(game.Frontier.FollowingDog, "The assigned dog should return on landing");
            Assert.IsNull(GameObject.Find("Fleet escort"));
        }

        [UnityTest] public IEnumerator IndexPackWaitsOutsideAnOccupiedBurrow()
        {
            game.Jump(Campaign.ThirdBurrow); yield return null;
            Player.walker.position = game.Outpost.Place(game.Outpost.Rooms.entrance);
            yield return Press(new Controls { systemView = true });
            yield return ClickText("SUMMARY");
            Assert.IsTrue(game.Escorts.pack, "A factory assigns one dog for the third burrow");
            yield return ClickText("DISMISS ROBODOG");
            Assert.IsFalse(game.Escorts.pack);
            yield return ClickText("CALL ROBODOG");
            Assert.IsTrue(game.Escorts.pack);
            yield return Press(new Controls { systemView = true });
            yield return Until(() => Object.FindObjectsByType<MachineMotion>().Count(u => u.name == "Robodog escort") == 1, 12);
            var dogs = Object.FindObjectsByType<MachineMotion>().Where(u => u.name == "Robodog escort").ToArray();
            Assert.AreEqual(1, dogs.Length);
            foreach (var dog in dogs)
            {
                Assert.IsFalse(Body.Dry((float3)dog.transform.position + Solar.Anchor));
                Assert.IsNotNull(dog.transform.Find("Torso/Escort jetpack"));
            }
            foreach (var dog in Object.FindObjectsByType<MachineMotion>().Where(u => u.name == "Robodog patrol"))
                Assert.IsNull(dog.transform.Find("Torso/Escort jetpack"));
            game.Frontier.CallDogs(); yield return null; yield return null;
            Assert.IsNull(GameObject.Find("Robodog escort"));
        }
#if UNITY_EDITOR
        [UnityTest] public IEnumerator IndexEnemyCombatUsesMatteSurfacesAndNoBlastLamp()
        {
            DeviceControls.SimulateHeadset = true;
            try
            {
                yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Main");
                game = Object.FindAnyObjectByType<Game>();
                yield return Until(() => game.Ready, 60);
                yield return null;
                Assert.IsFalse(Camera.main.allowHDR);
                Assert.IsNull(GameObject.Find("Global Volume"));
                var shell = (Material)typeof(Battle).GetField("broodShell", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game.Battle);
                var projectile = (Material)typeof(Battle).GetField("theirs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game.Battle);
                Assert.AreNotEqual("Infinigame/Hull", shell.shader.name);
                Assert.AreNotEqual("Infinigame/Flash", projectile.shader.name);
                Assert.AreEqual(0, shell.GetFloat("_Smoothness"));
                game.Jump(Campaign.FirstBurrow); yield return null;
                game.Effects.Explode(Player.Position, float3.zero, 2);
                yield return null; yield return null;
                Assert.IsFalse(Object.FindObjectsByType<Light>().Any(l => l.name == "Blast light" && l.enabled && l.intensity > 0));
            }
            finally { DeviceControls.SimulateHeadset = false; }
        }
#endif
        [UnityTest] public IEnumerator RefinementRepairBeamAndWeaponOutline()
        {
            game.Jump(1);
            yield return new WaitForSeconds(13);
            Assert.IsTrue(game.Tutorial.Repairing);
            var beam = GameObject.Find("Suit repair beam").GetComponent<LineRenderer>();
            Assert.IsTrue(beam.enabled);
            Assert.Greater(beam.sharedMaterial.color.b, beam.sharedMaterial.color.r);
            var eye = GameObject.Find("Hermit").transform.Find("Torso/Neck/Head/Three optics");
            Assert.Less(Vector3.Distance(eye.TransformPoint(0, 0.02f, 0.304f), beam.GetPosition(0)), 0.045f, "The repair sweep starts at the central lens");
            var glyph = Object.FindAnyObjectByType<WeaponGlyph>();
            Canvas.ForceUpdateCanvases();
            var mesh = glyph.canvasRenderer.GetMesh();
            Assert.Greater(mesh.vertexCount, 20, "The equipped weapon has a visible outline mesh");
            Assert.Greater(glyph.canvasRenderer.GetInheritedAlpha(), 0.5f);
            Assert.IsFalse(glyph.canvasRenderer.cull);
            Object.Destroy(mesh);
            yield return ReworkShot("revision3-repair");
        }
        [UnityTest] public IEnumerator ConstructionUsesTheLocalSiteWithoutAPauseMenu()
        {
            game.Jump(Campaign.SecondBurrow); yield return null;
            var second = Campaign.Site(Solar.Descriptor, Campaign.SecondBurrow);
            Stand(math.normalize(second * Body.radius + World(second) * 90), World(second));
            yield return Press(new Controls { ride = true });
            Assert.IsFalse(game.Paused);
            Assert.IsFalse(game.Frontier.CanBuild(1));
            Assert.AreEqual("Build robodog factory", game.Frontier.Construction);
            Assert.IsFalse(game.Frontier.VisibleBuild(1) || game.Frontier.VisibleBuild(2));
            game.Frontier.Local.factory = true;
            Assert.AreEqual("Robodog factory built", game.Frontier.Construction);
            StringAssert.Contains("FACTORY BUILT", game.Frontier.FactoryHint(0));
            for (int region = 0; region < 3; region++) { var front = game.Frontier.State(Home, region); front.aliens = 0; front.factory = front.mindDead = true; }
            game.Colonies.Add(new Colony { world = Home, region = game.Frontier.Region(Home, Player.Position), site = Player.Position });
            Assert.IsFalse(game.Frontier.CanBuild(1));
            Assert.AreEqual("Robodog factory built", game.Frontier.Construction);
            Assert.IsFalse(game.Frontier.CanBuild(2));
        }
        [UnityTest] public IEnumerator RefinementQualitySettingsKeepSixtyFrames()
        {
            yield return Choose(Game.Settings);
            Assert.AreEqual(60, Application.targetFrameRate);
            Assert.AreEqual(0, QualitySettings.vSyncCount, "A quality preset must not halve a 60 Hz display");
            Assert.IsFalse(game.Items.Any(item => item.StartsWith("AUTOMATIC QUALITY")));
        }
        [UnityTest] public IEnumerator RefinementConversationCanBeDismissedWithoutOpeningMenu()
        {
            game.Hermit.Greet();
            yield return null;
            yield return Press(new Controls { click = true, pointer = Vector2.zero });
            Assert.IsFalse(game.Hermit.Talking, "Clicking outside the dialogue closes it");
            Assert.IsFalse(game.Paused);
            game.Hermit.Greet();
            yield return Press(new Controls { menu = true });
            Assert.IsFalse(game.Hermit.Talking);
            Assert.IsFalse(game.Paused);
        }
        [UnityTest] public IEnumerator RefinementTouchActionsHideUnavailableEquipment()
        {
            game.Jump(2);
            yield return null;
            var device = game.GetComponent<DeviceControls>();
            var visible = typeof(DeviceControls).GetMethod("Visible", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsFalse((bool)visible.Invoke(device, new object[] { 8 }), "Recall is unavailable before the ship recovery mission");
            Assert.IsFalse((bool)visible.Invoke(device, new object[] { 13 }), "Cloak needs its equipment");
            Assert.IsNotNull(GameObject.Find("Move joystick"));
            Assert.IsNotNull(GameObject.Find("Look joystick"));
            var tools = GameObject.Find("Touch controls/Touch 3");
            Assert.AreEqual("TOOLS", tools.GetComponentInChildren<UnityEngine.UI.Text>().text);
            Assert.IsNotNull(tools.transform.Find("Wrist display"));
        }
        [UnityTest] public IEnumerator BurrowDemolitionCoreRestsBehindTheMind()
        {
            game.Jump(2);
            yield return null;
            Assert.Greater(game.Outpost.Local(game.Outpost.Prize).z, game.Outpost.Rooms.core.z);
            float3 core = math.normalizesafe(game.Outpost.Core);
            float floor = Body.GroundRadius(core);
            Body.Dig(core, 2);
            Assert.AreEqual(floor, Body.GroundRadius(core), "The living burrow must keep its floor until demolition");
            float3 up = math.normalizesafe(game.Outpost.Prize);
            Assert.AreEqual(Body.GroundRadius(up), math.length(game.Outpost.Prize), 0.15f);
        }
#if UNITY_EDITOR
        [UnityTest] public IEnumerator HeadsetMapKeepsTheViewUprightAndDamageSurroundsTheHead()
        {
            DeviceControls.SimulateHeadset = true;
            try
            {
                Player.flying = false;
                Player.health = Player.MaxHealth * 0.07f;
                yield return null;
                var visor = Camera.main.transform.Find("Full field visor tint").GetComponent<Renderer>();
                Assert.IsTrue(visor.enabled);
                Assert.Greater(visor.sharedMaterial.GetColor("_Tint").a, 0.3f);
                foreach (var axis in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                    Assert.IsTrue(visor.bounds.Contains(Camera.main.transform.position + axis));
                var forward = Camera.main.transform.forward;
                yield return Press(new Controls { systemView = true });
                Assert.IsTrue(Player.SystemView);
                Assert.Less(Vector3.Angle(forward, Camera.main.transform.forward), 1);
                Assert.IsNotNull(Player.MapCamera.targetTexture);
                Assert.AreNotEqual(Camera.main, Player.MapCamera);
                yield return Press(new Controls { menu = true });
                Assert.Less(Vector3.Angle(forward, Camera.main.transform.forward), 1);
                Player.flying = true;
                yield return null;
                Assert.Less(Vector3.Distance(Object.FindAnyObjectByType<Radar>().transform.position, Player.Cockpit.RadarSocket.position), 0.001f);
            }
            finally { DeviceControls.SimulateHeadset = false; }
        }
#endif
        [UnityTest] public IEnumerator TakingFireShowsTheFittedCloakControl()
        {
            game.Jump(Campaign.Citadel);
            Player.flying = false;
            Player.Hurt(2, "Enemy shot");
            yield return null; yield return null;
            var lesson = GameObject.Find("HUD").GetComponentsInChildren<UnityEngine.UI.Text>().First(item => item.text.Contains("CLOAK TO BREAK CONTACT"));
            StringAssert.Contains("R", lesson.text);
            yield return Press(new Controls { reload = true });
            Assert.IsTrue(Player.cloaked);
            StringAssert.Contains("FIRING REVEALS YOU", lesson.text);
        }

        IEnumerator ClickText(string words)
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            var text = UnityEngine.Object.FindObjectsByType<UnityEngine.UI.Text>().FirstOrDefault(item => item.enabled && item.text == words);
            Assert.IsNotNull(text, $"Missing {words} on map page {game.MapPage}, menu {game.Page}");
            Vector3 centre = text.rectTransform.TransformPoint(text.rectTransform.rect.center);
            Vector2 pointer = RectTransformUtility.WorldToScreenPoint(Camera.main, centre);
            Assert.GreaterOrEqual(game.GetComponent<Hud>().MapControlAt(pointer), 0, $"{words} accepts a click at its visible centre");
            yield return Press(new Controls { click = true, pointer = pointer });
        }

        [UnityTest] public IEnumerator RefinementMapPagesZoomAndGodMode()
        {
            yield return Press(new Controls { systemView = true });
            Assert.IsTrue(Player.SystemView); Assert.IsFalse(game.MapSummary);
            double clock = Solar.Clock;
            yield return Press(new Controls { cycle = 1 });
            Assert.Less(game.MapZoom, 1);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return ReworkShot("revision3-map");
            float zoom = game.MapZoom;
            yield return Press(new Controls { mapDrag = Vector2.right * 0.1f, mapPinch = 1.5f });
            Assert.Less(game.MapZoom, zoom);
            Assert.Less(game.MapPan.x, 0);
            yield return ClickText("SUIT ATTRIBUTES");
            Assert.AreEqual(2, game.MapPage);
            yield return ClickText("SUMMARY");
            Assert.IsTrue(game.MapSummary); Assert.AreEqual(clock, Solar.Clock);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return ReworkShot("revision3-summary");
            yield return Press(new Controls { systemView = true });
            yield return Press(new Controls { menu = true });
            yield return Press(new Controls { typed = "idgaf" });
            yield return Press(new Controls { menu = true });
            yield return Choose(Game.Cheats);
            while (!game.Items[game.Selected].StartsWith("INVULNERABLE")) yield return Press(new Controls { down = true });
            yield return Press(new Controls { confirm = true });
            float health = Player.health, hull = Player.hull;
            Player.Hurt(10000, "test");
            Assert.IsTrue(game.GodMode); Assert.AreEqual(health, Player.health); Assert.AreEqual(hull, Player.hull);
        }
        [UnityTest] public IEnumerator RefinementTwinBeamsAndShipRailCharge()
        {
            HoverAt(math.normalizesafe(Player.Position) * (Body.radius + 1200));
            yield return null; yield return null;
            yield return Press(new Controls { select = 3 });
            input.fire = true; yield return null; yield return null;
            var rays = game.Battle.GetComponentsInChildren<LineRenderer>().Where(ray => ray.enabled && (ray.name == "Weapon beam" || ray.name == "Twin rail trail")).ToArray();
            Assert.AreEqual(2, rays.Length);
            Assert.Greater(Vector3.Distance(rays[0].GetPosition(0), rays[1].GetPosition(0)), 3);
            input = default; yield return Seconds(0.2f);
            yield return Press(new Controls { select = 4 });
            float fired = game.Battle.Fired;
            input.fire = true; yield return Seconds(0.5f);
            Assert.Less(Camera.main.fieldOfView, 58, "Charging the ship rail zooms the flat display");
            Assert.AreEqual(fired, game.Battle.Fired); Assert.Greater(game.Battle.RailCharge, 0.35f);
            input.fire = false; yield return null; yield return null;
            Assert.Greater(game.Battle.Fired, fired);
        }
        [UnityTest] public IEnumerator RefinementLivingCitadelAndLiquidRemains()
        {
            yield return HoverOver(Solar.Station, 500);
            game.Outpost.Tick();
            Assert.IsNotNull(GameObject.Find("Folded membrane"));
            var lamps = Object.FindObjectsByType<Light>().Where(light => light.name == "Room light").ToArray();
            foreach (var floor in game.Outpost.Rooms.walls.Where(w => w.centre.y < 0 && w.half.y < 2))
                Assert.IsTrue(lamps.Any(light => math.lengthsq(((float3)light.transform.localPosition).xz - floor.centre.xz) < 22 * 22),
                    "Each occupied corridor cell should have local light");
            HoverAt(game.Outpost.Place(game.Outpost.Rooms.route[1] + new float3(0, 0, 12)));
            Player.ship.rotation = quaternion.identity;
            yield return ReworkShot("citadel-inner-membrane");
            Assert.AreEqual(3, game.Battle.Foes.Count(foe => foe.kind == FoeKind.Mind));
            Assert.IsTrue(game.Battle.Foes.Where(foe => foe.kind == FoeKind.Mind).All(foe => foe.size >= 6));
            Assert.GreaterOrEqual(game.Battle.Foes.Count(foe => foe.stationary), 6);
            Assert.AreEqual(12, game.Battle.Foes.Count(foe => foe.guardian && foe.kind == FoeKind.Drone));
            Assert.AreEqual(6, game.Battle.Foes.Count(foe => foe.guardian && foe.kind == FoeKind.Sentry && foe.caste == MotileCaste.Spitter));
            Assert.IsTrue(game.Outpost.Shield.active);
            foreach (var mind in game.Battle.Foes.Where(foe => foe.kind == FoeKind.Mind).Take(2).ToArray())
            { int i = game.Battle.Foes.IndexOf(mind); var killed = mind; killed.health = 0; game.Battle.Foes[i] = killed; }
            yield return null; yield return null;
            Assert.AreEqual(1, game.Outpost.Left); Assert.IsFalse(game.Outpost.Fallen);
            yield return Until(() => Object.FindAnyObjectByType<IchorPool>() != null);
            var pool = Object.FindAnyObjectByType<IchorPool>();
            Vector3 centre = pool.transform.localPosition;
            yield return Seconds(0.3f);
            Assert.Greater(pool.GetComponent<MeshFilter>().sharedMesh.vertexCount, 100);
            Assert.AreEqual(centre, pool.transform.localPosition);
            Assert.AreEqual("Infinigame/Ichor", pool.GetComponent<Renderer>().sharedMaterial.shader.name);
            Assert.GreaterOrEqual(game.Corpses.Count, 2);
            HoverAt(game.Outpost.Place(game.Outpost.Rooms.route[5] + new float3(0, 0, -20)));
            yield return ReworkShot("revision3-citadel-remains");
            var objective = Object.FindObjectsByType<UnityEngine.UI.Text>().First(text => text.enabled && text.text == "MISSION · " + game.Outpost.CitadelMark);
            var marker = (RectTransform)objective.transform.parent;
            Assert.Greater(marker.anchoredPosition.y, ((RectTransform)marker.parent).rect.height * 0.25f, "The mission bearing sits above the cockpit instruments");
        }
    }
}
