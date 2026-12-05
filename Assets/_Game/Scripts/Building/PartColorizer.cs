using UnityEngine;

namespace SkyForge.Building
{
    /// <summary>
    /// Sets a part's colour with a MaterialPropertyBlock instead of creating a new material per part.
    /// All parts keep sharing one material asset, which keeps memory low and draw calls batchable.
    /// </summary>
    public static class PartColorizer
    {
        // URP Lit's colour property. Looking the id up once is faster than using the string each time.
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

        public static void Apply(GameObject target, Color color)
        {
            foreach (Renderer renderer in target.GetComponentsInChildren<Renderer>())
            {
                renderer.GetPropertyBlock(Block);
                Block.SetColor(BaseColorId, color);
                renderer.SetPropertyBlock(Block);
            }
        }
    }
}
