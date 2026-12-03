using System;
using Unity.Mathematics;

namespace Infinigame
{
    // Glove and head poses are relative to the planted feet, independent of the observer's world origin.
    [Serializable] public class TrackedSuit
    {
        [Serializable] public struct Hand
        {
            public bool tracked;
            public float3 at;
            public quaternion rotation;
            public int fingers; // Five four-bit curls, starting with the thumb.
            public bool Valid => !tracked || math.lengthsq(at) < 64 && Unit(rotation) && (uint)fingers <= 0xfffff;
        }
        public bool tracked;
        public quaternion feet, head;
        public float3 offset, lean;
        public float crouch;
        public Hand left, right;
        static bool Unit(quaternion q) => math.abs(math.lengthsq(q.value) - 1) < 0.02f;
        public bool Valid => !tracked || Unit(feet) && Unit(head) && math.lengthsq(offset) < 64 && math.lengthsq(lean) < 1
            && crouch >= 0 && crouch <= 2 && left.Valid && right.Valid;
    }
}
