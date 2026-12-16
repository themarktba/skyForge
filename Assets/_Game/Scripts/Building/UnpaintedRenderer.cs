using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// Put this on a part's child renderer to keep its own material colour when the player paints the part
    /// (e.g. a wheel's rubber tyre stays black; only the hub takes the paint).
    /// The ghost preview still tints it, so placement previews look whole.
    /// </summary>
    public class UnpaintedRenderer : MonoBehaviour
    {
    }
}
