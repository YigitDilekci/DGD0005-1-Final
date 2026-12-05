using FishNet.Object;
using UnityEngine;

/// <summary>
/// Server-only spawner that spawns red enemy spheres periodically at a safe distance from all alive players.
/// </summary>
public class EnemySpawner : NetworkBehaviour
{
    [SerializeField] private NetworkObject enemyPrefab;
    [SerializeField] private float spawnInterval = 0.75f;
    [SerializeField] private int maxEnemies = 35;
    [SerializeField] private int spawnPerWave = 2;
    [SerializeField] private float minDistanceFromPlayers = 10f;

    private float _timer;

    private void Update()
    {
        if (!IsServerInitialized) return;
        if (enemyPrefab == null) return;
        if (ArenaGameState.Instance == null || ArenaGameState.Instance.MatchOver.Value) return;
        if (!HasAnyAlivePlayer()) return;

        _timer += Time.deltaTime;
        if (_timer < spawnInterval) return;
        _timer = 0f;

        for (int i = 0; i < spawnPerWave; i++)
        {
            if (NetworkEnemy.All.Count >= maxEnemies) break;

            if (TryFindSpawnPosition(out Vector3 spawnPos))
            {
                NetworkObject enemyNob = Instantiate(enemyPrefab, spawnPos, Quaternion.identity);
                ServerManager.Spawn(enemyNob);
            }
        }
    }

    private bool HasAnyAlivePlayer()
    {
        foreach (PlayerShooterController p in PlayerShooterController.All)
        {
            if (p != null && p.IsAlive.Value && p.PlayerSlot.Value < 2)
                return true;
        }
        return false;
    }

    private bool TryFindSpawnPosition(out Vector3 pos)
    {
        float minSq = minDistanceFromPlayers * minDistanceFromPlayers;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            float x = Random.Range(-ArenaConfig.HalfWidth + 1.2f, ArenaConfig.HalfWidth - 1.2f);
            float z = Random.Range(-ArenaConfig.HalfDepth + 1.2f, ArenaConfig.HalfDepth - 1.2f);
            Vector3 candidate = new Vector3(x, ArenaConfig.EntityY, z);

            bool tooClose = false;
            foreach (PlayerShooterController p in PlayerShooterController.All)
            {
                if (p == null || !p.IsAlive.Value || p.PlayerSlot.Value >= 2) continue;
                Vector3 diff = p.transform.position - candidate;
                diff.y = 0f;
                if (diff.sqrMagnitude < minSq)
                {
                    tooClose = true;
                    break;
                }
            }

            if (!tooClose)
            {
                pos = candidate;
                return true;
            }
        }

        // Fallback: pick farthest corner from center
        pos = new Vector3(ArenaConfig.HalfWidth - 1.5f, ArenaConfig.EntityY, ArenaConfig.HalfDepth - 1.5f);
        return true;
    }
}
