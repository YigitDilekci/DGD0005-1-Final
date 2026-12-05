using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;

/// <summary>
/// Server-authoritative yellow forward-facing capsule projectile.
/// Moves on the server, destroys both itself and any red enemy sphere on impact, and awards score.
/// </summary>
public class NetworkBullet : NetworkBehaviour
{
    public static readonly List<NetworkBullet> All = new List<NetworkBullet>();

    [SerializeField] private float speed = 22f;
    [SerializeField] private float lifetime = 2.5f;
    [SerializeField] private float hitRadius = 0.85f;

    private int _ownerSlot;
    private Vector3 _dir = Vector3.forward;
    private float _elapsed;

    public void ServerInit(int ownerSlot, Vector3 direction)
    {
        _ownerSlot = ownerSlot;
        direction.y = 0f;
        _dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
        transform.rotation = Quaternion.LookRotation(_dir, Vector3.up);
        _elapsed = 0f;
    }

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

        _elapsed += Time.deltaTime;
        transform.position += _dir * speed * Time.deltaTime;

        if (_elapsed >= lifetime || ArenaConfig.IsOutsideArena(transform.position, 2f))
        {
            ServerDespawnSelf();
            return;
        }

        // Check collision with red enemy spheres
        float hitSq = hitRadius * hitRadius;
        for (int i = NetworkEnemy.All.Count - 1; i >= 0; i--)
        {
            NetworkEnemy enemy = NetworkEnemy.All[i];
            if (enemy == null || !enemy.IsSpawned) continue;

            Vector3 diff = enemy.transform.position - transform.position;
            diff.y = 0f;
            if (diff.sqrMagnitude <= hitSq)
            {
                ServerManager.Despawn(enemy.NetworkObject);
                ArenaGameState.Instance?.ServerAddScore(_ownerSlot, 1);
                ServerDespawnSelf();
                return;
            }
        }
    }

    private void ServerDespawnSelf()
    {
        if (IsSpawned)
            ServerManager.Despawn(NetworkObject);
    }
}
