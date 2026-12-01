using System.Linq;
using Infinigame.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Infinigame
{
    public class SuitTutorial : MonoBehaviour
    {
        public Game game;
        public int Phase { get; private set; }
        bool wakeSpoken;
        public float Elapsed { get; private set; }
        float looked;
        float3 start;
        public string Hint => game.Buried ? $"{(DeviceControls.VR ? "PUNCH UP ONCE WITH EACH HAND" : DeviceControls.Fire)} · {game.Wording("digOverhead")}  {game.Dug}/{Game.Digs}"
            : game.Visiting && game.Stage == Campaign.Buried ? "WAITING FOR THE HOST TO SURFACE"
            : game.Visiting && game.Stage == Campaign.Stranger ? Phase < 3 ? "HOST RESTORING SUITS" : Phase == 3 ? "HOST TESTING OPTICS" : Phase == 4 ? "HOST TESTING MOVEMENT" : "HOST ENGAGING FIRST FIGHTER"
            : game.Outpost.Demolition > 0 ? game.Wording(game.Outpost.ClearOfDemolition ? "waitForBlast" : "blastRadius")
            : game.Outpost.EquipmentReady ? DeviceControls.Use + " · " + game.Wording("collect")
            : game.Outpost.SiteCleared ? DeviceControls.Key("B", "LT + D-PAD DOWN", "… / BUILD", "WRIST BUILD") + " · " + game.Outpost.FactoryOrder.ToUpperInvariant()
            : game.Outpost.Fallen && game.Stage != Campaign.Citadel ? $"{DeviceControls.Use} · {game.Wording("armCoreHint")}"
            : game.Stage == Campaign.FirstBurrow ? !game.Outpost.Rooms.walls.Last().broken ? $"{DeviceControls.Fire} · {game.Wording("punchDoor")}" : $"{DeviceControls.Fire} · {game.Wording("punchMind")}"
            : game.Stage == Campaign.SecondBurrow ? game.Wording("branchHint")
            : game.Stage == Campaign.ThirdBurrow ? game.Wording("orbitHint")
            : game.Stage == Campaign.Recovery ? game.Player.NearShip ? DeviceControls.Use + " · " + game.Wording("boardShip")
                : game.Player.InSpace ? game.Wording("holdForShip") : DeviceControls.Key("SPACE", "RB", "LIFT", "L TRIGGER") + " · " + game.Wording("climbShip")
            : game.Stage > Campaign.Recovery ? game.Stage < Campaign.Citadel && game.Outpost.World == game.System.Reference && !game.Outpost.Fallen ? game.Outpost.Instruction : ""
            : Phase < 3 ? game.Wording("repairHint")
            : Phase == 3 ? $"{DeviceControls.Look} · {game.Wording("lookShip")}"
            : Phase == 4 ? $"{DeviceControls.Move} · {game.Wording("walk")}" : $"{DeviceControls.Fire} · {game.Wording("punchFighter")}";
        public bool PointingAtShip => game.Stage == Campaign.Stranger && Phase == 3;
        public bool Repairing => game.Stage == Campaign.Stranger && Phase == 2;
        public float RepairProgress => math.saturate(Elapsed / 4.5f);
        public bool Locked => game.Stage == Campaign.Stranger && Phase < 5;
        public void Reset() { Phase = 0; Elapsed = looked = 0; wakeSpoken = false; }
        public void Synchronise(int phase, float elapsed)
        {
            if (game.Visiting && phase != Phase && game.Stage == Campaign.Stranger)
            {
                string line = phase == 1 ? "rescue" : phase == 3 ? "optics" : phase == 4 ? "legs" : phase == 5 ? "fighter" : null;
                if (line != null) game.Hermit.Remark(game.Wording(line));
            }
            if (phase == 4 && Phase != 4) start = game.Player.Position;
            Phase = phase; Elapsed = elapsed;
        }
        public void Filter(ref Controls c)
        {
            if (game.Buried)
            {
                if (!wakeSpoken)
                {
                    wakeSpoken = true;
                    game.Hermit.Remark(game.Wording("wake"), brief: true);
                }
                if (game.Stage == Campaign.Buried) game.Speech.Prepare(game.Wording("rescue"));
                c.look = c.move = Vector2.zero; c.jump = false;
                return;
            }
            if (game.Stage == Campaign.Buried) { c = default; c.interfaceActive = true; return; }
            if (game.Stage != Campaign.Stranger) return;
            if (!game.Visiting) Lead(c);
            if (Phase < 4) { c.move = Vector2.zero; c.jump = false; }
            if (Phase < 3) c.look = Vector2.zero;
            if (Phase < 5) { c.interfaceActive = true; c.fire = c.talk = c.interact = c.travel = c.ride = false; }
        }
        void Lead(Controls c)
        {
            if (Phase == 0)
            {
                game.Hermit.Remark(game.Wording("rescue"));
                Phase = 1; Elapsed = 0;
            }
            Elapsed += Time.deltaTime;
            if (Phase == 1 && Elapsed > 12 && !game.Speech.Speaking)
            {
                Phase = 2; Elapsed = 0;
            }
            if (Phase == 2 && Elapsed > 4.5f)
            {
                Phase = 3; Elapsed = 0;
                game.Hermit.Remark(game.Wording("optics"));
            }
            if (Phase == 3)
            {
                looked += c.look.magnitude;
                if (Elapsed > 5 && !game.Speech.Speaking && (looked > 45 || DeviceControls.VR))
                {
                    Phase = 4; start = game.Player.Position;
                    game.Hermit.Remark(game.Wording("legs"));
                }
            }
            if (Phase == 4 && math.distance(start, game.Player.Position) > 3 && !game.Speech.Speaking)
            {
                Phase = 5;
                float3 point = game.Player.Position + game.Player.walker.forward * 18 + math.normalizesafe(math.cross(math.normalizesafe(game.Player.Position), game.Player.walker.forward)) * 12;
                float3 up = math.normalize(point);
                game.Battle.Add(FoeKind.Sentry, up * (game.System.ReferenceBody.GroundRadius(up) + 0.9f));
                game.Hermit.Remark(game.Wording("fighter"));
            }
            if (Phase == 5 && !game.Battle.Foes.Exists(foe => foe.kind == FoeKind.Sentry && foe.health > 0)) game.Advance();
        }
    }
}
