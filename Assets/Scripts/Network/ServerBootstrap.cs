using System;
using System.Linq;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;

/// <summary>
/// Automatically starts the FishNet server when launched headless (-batchmode / -server / UNITY_SERVER).
/// </summary>
[RequireComponent(typeof(NetworkManager))]
public class ServerBootstrap : MonoBehaviour
{
    [SerializeField] private int headlessTargetFrameRate = 60;

    private void Start()
    {
        NetworkManager nm = GetComponent<NetworkManager>();
        string reason = GetAutoStartReason();
        if (reason == null) return;

        Transport t = nm.TransportManager.Transport;
        ushort port = ReadPort(t.GetPort());
        t.SetPort(port);
        t.SetServerBindAddress("0.0.0.0", IPAddressType.IPv4);

        if (Application.isBatchMode)
        {
            Application.targetFrameRate = headlessTargetFrameRate;
            QualitySettings.vSyncCount = 0;
        }

        if (!nm.ServerManager.Started)
            nm.ServerManager.StartConnection();

        Debug.Log($"[Server] Auto-started ({reason}) on UDP port {port}.");
    }

    private static string GetAutoStartReason()
    {
#if UNITY_SERVER && !UNITY_EDITOR
        return "Dedicated Server build";
#else
        string[] args = Environment.GetCommandLineArgs();
        if (Application.isBatchMode) return "-batchmode";
        if (args.Contains("-server")) return "-server argument";
        return null;
#endif
    }

    private static ushort ReadPort(ushort fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "-port" && ushort.TryParse(args[i + 1], out ushort p))
                return p;
        }
        return fallback;
    }
}
