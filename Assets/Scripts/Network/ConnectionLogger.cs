using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

/// <summary>
/// Logs server, remote client, local client, and host connection lifecycle events.
/// </summary>
public class ConnectionLogger : MonoBehaviour
{
    private NetworkManager _nm;

    private void Start()
    {
        _nm = InstanceFinder.NetworkManager;
        if (_nm == null) return;

        _nm.ServerManager.OnServerConnectionState += OnServerState;
        _nm.ServerManager.OnRemoteConnectionState += OnRemoteState;
        _nm.ClientManager.OnClientConnectionState += OnClientState;
    }

    private void OnDestroy()
    {
        if (_nm == null) return;
        _nm.ServerManager.OnServerConnectionState -= OnServerState;
        _nm.ServerManager.OnRemoteConnectionState -= OnRemoteState;
        _nm.ClientManager.OnClientConnectionState -= OnClientState;
    }

    private void OnServerState(ServerConnectionStateArgs args)
    {
        Debug.Log($"[Server] {args.ConnectionState}");
        if (args.ConnectionState == LocalConnectionState.Started)
            Debug.Log($"[Server] Listening on UDP {_nm.TransportManager.Transport.GetPort()}, tick rate {_nm.TimeManager.TickRate}.");
    }

    private void OnRemoteState(NetworkConnection conn, RemoteConnectionStateArgs args)
    {
        string verb = args.ConnectionState == RemoteConnectionState.Started ? "connected" : "disconnected";
        Debug.Log($"[Server] Client {conn.ClientId} {verb}. Total clients: {_nm.ServerManager.Clients.Count}");
    }

    private void OnClientState(ClientConnectionStateArgs args)
    {
        Debug.Log($"[Client] {args.ConnectionState}");
        if (args.ConnectionState == LocalConnectionState.Started)
        {
            Debug.Log($"[Client] Connected. Server assigned ClientId = {_nm.ClientManager.Connection.ClientId}.");
            if (_nm.ServerManager.Started)
                Debug.Log("[Host] Running as Listen Server (Server + Client in one process). RTT = 0 ms.");
        }
    }
}
