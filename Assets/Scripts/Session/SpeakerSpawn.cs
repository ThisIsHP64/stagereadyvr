using System.Collections;
using UnityEngine;

namespace StageReadyVR.Session
{
    /// <summary>
    /// Puts the speaker at this transform when a session scene opens. The xr rig is
    /// moved so the tracked head, not the rig origin, lands here and looks along this
    /// transform's forward, whatever spot of the real room the user stands in. This
    /// transform sits on the floor, and the rig base is put at that height: floor
    /// tracking then places the eyes at the user's real standing height above it.
    /// </summary>
    public sealed class SpeakerSpawn : MonoBehaviour
    {
        [Tooltip("The xr origin root to move")]
        [SerializeField] Transform rig;
        [Tooltip("The tracked head camera inside the rig")]
        [SerializeField] Transform head;
        [Tooltip("Longest wait for head tracking before aligning with whatever pose there is")]
        [SerializeField] float trackingTimeout = 1.5f;

        public Transform Rig => rig;
        public Transform Head => head;

        public void Configure(Transform rigRoot, Transform headCamera)
        {
            rig = rigRoot;
            head = headCamera;
        }

        IEnumerator Start()
        {
            if (rig == null || head == null)
            {
                Debug.LogWarning("[SpeakerSpawn] rig or head not assigned; the speaker stays where the scene put them.");
                yield break;
            }

            // the first frames report the untracked editor pose, so wait for the head to move or time out
            Vector3 start = head.localPosition;
            float until = Time.realtimeSinceStartup + trackingTimeout;
            while (head.localPosition == start && Time.realtimeSinceStartup < until) yield return null;
            yield return null;

            Recenter();
        }

        /// <summary>Moves the rig so the head stands here facing forward. Safe to call again, for example after a headset recenter.</summary>
        public void Recenter()
        {
            if (rig == null || head == null) return;
            SpawnMath.AlignRig(rig.position, rig.rotation, head.position, head.forward,
                transform.position, transform.forward, out Vector3 position, out Quaternion rotation);
            rig.SetPositionAndRotation(position, rotation);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.38f, 0.61f, 1f);
            Gizmos.DrawWireSphere(transform.position, 0.2f);
            Gizmos.DrawRay(transform.position, transform.forward * 0.8f);
        }
    }

    public static class SpawnMath
    {
        /// <summary>
        /// The rig pose that turns the head's flat forward onto target forward, about the
        /// head's own vertical axis, then slides it horizontally onto the target. The rig
        /// base takes the target's height, because the target marks the floor and floor
        /// tracking adds the user's real eye height on top. The rig stays upright.
        /// </summary>
        public static void AlignRig(Vector3 rigPosition, Quaternion rigRotation, Vector3 headPosition, Vector3 headForward,
            Vector3 targetPosition, Vector3 targetForward, out Vector3 newRigPosition, out Quaternion newRigRotation)
        {
            float turnBy = 0f;
            if (TryYaw(headForward, out float headYaw) && TryYaw(targetForward, out float targetYaw))
                turnBy = Mathf.DeltaAngle(headYaw, targetYaw);

            Quaternion turn = Quaternion.AngleAxis(turnBy, Vector3.up);
            newRigPosition = headPosition + turn * (rigPosition - headPosition);
            newRigRotation = turn * rigRotation;

            Vector3 slide = targetPosition - headPosition;
            slide.y = 0f;
            newRigPosition += slide;
            newRigPosition.y = targetPosition.y;
        }

        /// <summary>Compass heading of a direction in degrees; false when it points straight up or down.</summary>
        public static bool TryYaw(Vector3 direction, out float yaw)
        {
            direction.y = 0f;
            yaw = 0f;
            if (direction.sqrMagnitude < 1e-6f) return false;
            yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            return true;
        }
    }
}
