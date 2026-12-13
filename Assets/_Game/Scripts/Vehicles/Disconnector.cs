using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// A disconnector: holds the part on its top face as if glued, until its key is pressed. Then it lets go
    /// for good (drop cargo, a stage, a trailer). Going back to Build and driving again joins it up again.
    /// The <see cref="Machine"/> calls <see cref="SetKey"/> every frame.
    /// </summary>
    public class Disconnector : MonoBehaviour
    {
        private Joint joint;
        private bool wasDown;

        /// <summary>True once it has let go.</summary>
        public bool Released { get; private set; }

        public void Init(Joint holdJoint)
        {
            joint = holdJoint;
        }

        /// <summary>The disconnector's key, every frame: pressing it lets go.</summary>
        public void SetKey(bool down)
        {
            if (down && !wasDown) Release();
            wasDown = down;
        }

        public void Release()
        {
            if (Released) return;
            Released = true;
            if (joint != null)
            {
                // Wake both sides, so a resting part drops at once.
                if (joint.connectedBody != null) joint.connectedBody.WakeUp();
                joint.GetComponent<Rigidbody>().WakeUp();
                Destroy(joint);
            }
        }
    }
}
