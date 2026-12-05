using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// Server-authoritative red enemy sphere. Chases the nearest alive player and ends the match on contact.
/// </summary>
public class NetworkEnemy : NetworkBehaviour
{
    public static readonly List<NetworkEnemy> All = new List<NetworkEnemy>();

    [SerializeField] private float moveSpeed = 1.6f;
    [SerializeField] private float playerTouchRadius = 0.95f;

    public override void OnStartServer()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    public override void OnStopServer()
    {
        All.Remove(this);
    }

    private void Update()
    {
        if (!IsServerInitialized) return;
        if (ArenaGameState.Instance == null || ArenaGameState.Instance.MatchOver.Value) return;

        PlayerShooterController nearest = FindNearestAlivePlayer();
        if (nearest == null) return;

        Vector3 toPlayer = nearest.transform.position - transform.position;
        toPlayer.y = 0f;
        float distSq = toPlayer.sqrMagnitude;

        if (distSq <= playerTouchRadius * playerTouchRadius)
        {
            if (!ArenaGameState.Instance.Invincible.Value)
                ArenaGameState.Instance.ServerPlayerDied(nearest);
            return;
        }

        if (distSq > 0.0001f)
        {
            Vector3 dir = toPlayer.normalized;
            transform.position += dir * moveSpeed * Time.deltaTime;
            ArenaConfig.ClampToArena(transform, 0.55f);
        }
    }

    private PlayerShooterController FindNearestAlivePlayer()
    {
        PlayerShooterController best = null;
        float bestDistSq = float.MaxValue;

        foreach (PlayerShooterController p in PlayerShooterController.All)
        {
            if (p == null || !p.IsAlive.Value || p.PlayerSlot.Value >= 2) continue;
            Vector3 d = p.transform.position - transform.position;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq < bestDistSq)
            {
                bestDistSq = sq;
                best = p;
            }
        }
        return best;
    }
}
