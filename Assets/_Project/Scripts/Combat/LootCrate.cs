using Sweep.Items;
using Unity.Netcode;
using UnityEngine;

namespace Sweep.Combat
{
    [RequireComponent(typeof(ItemContainer))]
    public sealed class LootCrate : NetworkBehaviour
    {
        private const float EmptyDelay = 20f;

        [Tooltip("Modellen per soort; het eerste waarvan de sleutel in de titel voorkomt wordt getoond, anders het laatste.")]
        [SerializeField] private GameObject[] looks = new GameObject[0];
        [SerializeField] private string[] lookKeys = new string[0];

        private bool lookChosen;
        private ItemContainer container;
        private float emptySince = -1f;

        private void Awake()
        {
            container = GetComponent<ItemContainer>();
        }

        /// <summary>Alleen voor de prefab-bouwer.</summary>
        public void SetLooks(GameObject[] models, string[] keys)
        {
            looks = models;
            lookKeys = keys;
        }

        // De titel komt van de server ("Militaire kist", "Medische kist", "Houten kist") en bepaalt het model.
        private void ChooseLook()
        {
            string title = container.Title;
            if (string.IsNullOrEmpty(title))
            {
                return;
            }

            lookChosen = true;
            int chosen = looks.Length - 1;
            for (int i = 0; i < looks.Length && i < lookKeys.Length; i++)
            {
                if (title.IndexOf(lookKeys[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    chosen = i;
                    break;
                }
            }

            for (int i = 0; i < looks.Length; i++)
            {
                if (looks[i] != null)
                {
                    looks[i].SetActive(i == chosen);
                }
            }
        }

        private void Update()
        {
            if (!IsSpawned)
            {
                return;
            }

            if (!lookChosen)
            {
                ChooseLook();
            }

            if (!IsServer)
            {
                return;
            }

            if (!container.IsEmptyContainer)
            {
                emptySince = -1f;
                return;
            }

            if (emptySince < 0f)
            {
                emptySince = Time.time;
            }
            else if (Time.time - emptySince >= EmptyDelay)
            {
                NetworkObject.Despawn(true);
            }
        }
    }
}
