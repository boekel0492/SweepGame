using UnityEngine;

namespace Sweep.Items
{
    /// <summary>Uniform over het spelersmodel (gemaakt door Editor/GuardOutfit): aan of uit, met de huid en kleren eronder.</summary>
    public sealed class OutfitSwitch : MonoBehaviour
    {
        [SerializeField] private SkinnedMeshRenderer uniform;
        [SerializeField] private SkinnedMeshRenderer body;
        [SerializeField] private Material[] bodyBare;
        [SerializeField] private Material[] bodyUnderUniform;
        [SerializeField] private Renderer[] hidden;

        public void Wear()
        {
            Set(true);
        }

        public void Set(bool on)
        {
            uniform.gameObject.SetActive(on);
            body.sharedMaterials = on ? bodyUnderUniform : bodyBare;
            foreach (Renderer part in hidden)
            {
                part.enabled = !on;
            }
        }
    }
}
