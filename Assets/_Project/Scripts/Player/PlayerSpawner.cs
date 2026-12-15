using UnityEngine;

namespace Sweep.Player
{
    public sealed class PlayerSpawner : MonoBehaviour
    {
        [SerializeField] private PlayerController playerPrefab;
        [SerializeField] private Transform[] spawnPoints;

        public PlayerController LocalPlayer { get; private set; }

        private void Awake()
        {
            if (playerPrefab == null)
            {
                return;
            }

            Transform point = PickSpawnPoint();
            Vector3 position = point != null ? point.position : transform.position;
            Quaternion rotation = point != null ? Quaternion.Euler(0f, point.eulerAngles.y, 0f) : transform.rotation;

            LocalPlayer = Instantiate(playerPrefab, position, rotation);
            LocalPlayer.name = "Player (Local)";
        }

        private Transform PickSpawnPoint()
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                return null;
            }

            return spawnPoints[Random.Range(0, spawnPoints.Length)];
        }
    }
}
