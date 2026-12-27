using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// Tints a greybox primitive without a material asset: the colour is applied to the default
    /// material through a MaterialPropertyBlock.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Renderer))]
    public sealed class GreyboxColor : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public Color color = Color.gray;

        private MaterialPropertyBlock block;

        private void OnEnable()
        {
            Apply();
        }

        private void OnValidate()
        {
            Apply();
        }

        public void SetColor(Color newColor)
        {
            color = newColor;
            Apply();
        }

        private void Apply()
        {
            var target = GetComponent<Renderer>();
            if (target == null)
            {
                return;
            }

            if (block == null)
            {
                block = new MaterialPropertyBlock();
            }

            target.GetPropertyBlock(block);
            block.SetColor(ColorId, color);
            target.SetPropertyBlock(block);
        }
    }
}
