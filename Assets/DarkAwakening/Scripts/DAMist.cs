using UnityEngine;

namespace DarkAwakening
{
    /// <summary>Slowly turns a ground-mist layer around the vertical axis so the fog drifts.</summary>
    public class DAMist : MonoBehaviour
    {
        public float degreesPerSecond = 0.3f;

        void Update()
        {
            transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World);
        }
    }
}
