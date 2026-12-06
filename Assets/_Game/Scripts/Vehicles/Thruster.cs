using UnityEngine;

namespace SkyForge.Vehicles
{
    /// <summary>
    /// Pushes its body towards the part's local +Z while active (the nozzle and flame are at -Z).
    /// The <see cref="Machine"/> sets <see cref="Amount"/> from the thruster's key.
    /// </summary>
    public class Thruster : MonoBehaviour
    {
        /// <summary>0..1: how hard to push right now.</summary>
        public float Amount { get; set; }

        private Rigidbody body;
        private float power; // newtons
        private Transform flame;
        private Vector3 flameScale;
        private float shownAmount;

        public void Init(Rigidbody vehicleBody, float powerNewtons)
        {
            body = vehicleBody;
            power = powerNewtons;
            flame = transform.Find("Flame");
            if (flame != null)
            {
                flameScale = flame.localScale;
                flame.gameObject.SetActive(false);
            }
        }

        private void FixedUpdate()
        {
            if (body == null || Amount <= 0f) return;
            body.AddForceAtPosition(transform.forward * (power * Amount), transform.position);
        }

        private void Update()
        {
            if (flame == null) return;
            // The flame grows and shrinks smoothly, with a little flicker.
            shownAmount = Mathf.MoveTowards(shownAmount, Amount, Time.deltaTime * 8f);
            bool visible = shownAmount > 0.02f;
            if (flame.gameObject.activeSelf != visible) flame.gameObject.SetActive(visible);
            if (!visible) return;
            float flicker = 1f + Mathf.Sin(Time.time * 47f) * 0.08f;
            flame.localScale = new Vector3(flameScale.x, flameScale.y, flameScale.z * shownAmount * flicker);
        }
    }
}
