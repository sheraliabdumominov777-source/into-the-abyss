using UnityEngine;

namespace IntoTheAbyss.Player
{
    /// <summary>
    /// Procedural pose layer on top of the diver's Animator, applied in LateUpdate:
    /// two-bone arm IK (hands on the helm wheel, holding and swinging tools) and a seated leg pose.
    /// Works with the diver rig's bone names (UpperArm.R, LowerArm.R, Hand.R, UpperLeg.L ...).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class DiverPose : MonoBehaviour
    {
        public Transform rigRoot;

        public struct ArmGoal
        {
            public bool active;
            public Vector3 hand;       // world target for the wrist
            public Vector3 elbowHint;  // world direction the elbow should bend towards
            public float weight;
        }

        [HideInInspector] public ArmGoal right, left;
        [HideInInspector] public float seated;          // 0..1 blend of the sitting legs
        /// <summary>Called after the arms are posed (ToolHolder puts the tool into the hand here).</summary>
        public System.Action AfterPose;

        Transform upR, loR, handR, upL, loL, handL, legUpL, legLoL, footL, legUpR, legLoR, footR, hips;
        float wR, wL;

        public Transform HandR => handR;
        public Transform ShoulderR => upR;

        bool inited;

        void Awake() => EnsureInit();

        public void EnsureInit()
        {
            if (inited) return;
            inited = true;
            if (!rigRoot) rigRoot = GetComponentInChildren<Animator>().transform;
            upR = Find("UpperArm.R"); loR = Find("LowerArm.R"); handR = Find("Hand.R");
            upL = Find("UpperArm.L"); loL = Find("LowerArm.L"); handL = Find("Hand.L");
            legUpL = Find("UpperLeg.L"); legLoL = Find("LowerLeg.L"); footL = Find("Foot.L");
            legUpR = Find("UpperLeg.R"); legLoR = Find("LowerLeg.R"); footR = Find("Foot.R");
            hips = Find("Hips");
        }

        Transform Find(string n)
        {
            foreach (var t in rigRoot.GetComponentsInChildren<Transform>(true))
                if (t.name == n) return t;
            return null;
        }

        /// <summary>Apply the current goals at full weight right now (editor previews).</summary>
        public void ApplyNow()
        {
            EnsureInit();
            if (seated > 0.001f) PoseLegs(seated);
            if (right.active) Arm(upR, loR, handR, right.hand, right.elbowHint, right.weight);
            if (left.active) Arm(upL, loL, handL, left.hand, left.elbowHint, left.weight);
        }

        void LateUpdate()
        {
            if (seated > 0.001f) PoseLegs(seated);
            wR = Mathf.MoveTowards(wR, right.active ? right.weight : 0f, Time.deltaTime * 5f);
            wL = Mathf.MoveTowards(wL, left.active ? left.weight : 0f, Time.deltaTime * 5f);
            if (wR > 0.001f) Arm(upR, loR, handR, right.hand, right.elbowHint, wR);
            if (wL > 0.001f) Arm(upL, loL, handL, left.hand, left.elbowHint, wL);
            AfterPose?.Invoke();
        }

        static void Aim(Transform bone, Vector3 childPos, Vector3 target, float w)
        {
            Vector3 cur = childPos - bone.position, des = target - bone.position;
            if (cur.sqrMagnitude < 1e-8f || des.sqrMagnitude < 1e-8f) return;
            var q = Quaternion.FromToRotation(cur, des);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, q, w) * bone.rotation;
        }

        /// <summary>Two-bone IK: place the wrist on target, bending the elbow towards hint.</summary>
        static void Arm(Transform up, Transform lo, Transform hand, Vector3 target, Vector3 hint, float w)
        {
            if (!up || !lo || !hand) return;
            Vector3 s = up.position;
            float a = Vector3.Distance(s, lo.position), b = Vector3.Distance(lo.position, hand.position);
            Vector3 toT = target - s;
            float d = Mathf.Clamp(toT.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
            Vector3 dir = toT.normalized;
            float cosA = Mathf.Clamp((a * a + d * d - b * b) / (2 * a * d), -1f, 1f);
            Vector3 bend = Vector3.ProjectOnPlane(hint, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
            bend.Normalize();
            Vector3 elbow = s + dir * (a * cosA) + bend * (a * Mathf.Sqrt(1f - cosA * cosA));
            Aim(up, lo.position, elbow, w);
            Aim(lo, hand.position, s + dir * d, w);
        }

        void PoseLegs(float w)
        {
            Vector3 fwd = transform.forward, down = -transform.up, side = transform.right;
            if (legUpL) { Aim(legUpL, legLoL.position, legUpL.position + (fwd * 0.95f - side * 0.08f + down * 0.05f), w); }
            if (legUpR) { Aim(legUpR, legLoR.position, legUpR.position + (fwd * 0.95f + side * 0.08f + down * 0.05f), w); }
            if (legLoL && footL) Aim(legLoL, footL.position, legLoL.position + (down * 0.92f + fwd * 0.25f), w);
            if (legLoR && footR) Aim(legLoR, footR.position, legLoR.position + (down * 0.92f + fwd * 0.25f), w);
        }
    }
}
