using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using UnityEngine;

// Lives on the NetworkManager. Sends this player's permanent ID when connecting,
// and (on the host) checks every join request and remembers which client is which player.
[RequireComponent(typeof(NetworkManager))]
public class ConnectionHandler : MonoBehaviour
{
    public static ConnectionHandler Instance { get; private set; }

    private NetworkManager nm;

    // Host only: network client ID (changes every session) -> permanent player ID.
    private readonly Dictionary<ulong, string> playerIdsByClient = new();

    private void Awake()
    {
        Instance = this;
        nm = GetComponent<NetworkManager>();

        // Turned on in code so the NetworkManager checkbox can't be forgotten.
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = ApproveConnection;
        nm.OnClientDisconnectCallback += OnClientDisconnected;
    }

    private void OnDestroy()
    {
        if (nm != null)
        {
            nm.ConnectionApprovalCallback = null;
            nm.OnClientDisconnectCallback -= OnClientDisconnected;
        }
        if (Instance == this) Instance = null;
    }

    // ---------- Starting a session ----------

    public bool StartHost()
    {
        if (!PrepareToConnect()) return false;
        return nm.StartHost();
    }

    public bool StartClient()
    {
        if (!PrepareToConnect()) return false;
        return nm.StartClient();
    }

    private bool PrepareToConnect()
    {
        if (PlayerIdentity.CurrentStatus != PlayerIdentity.Status.SignedIn)
        {
            Debug.LogWarning("[Connection] Can't connect before signing in");
            return false;
        }

        playerIdsByClient.Clear();
        if (SaveManager.Instance != null) SaveManager.Instance.ResetSession();

        // This travels with the join request and arrives in ApproveConnection on the host.
        nm.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(PlayerIdentity.PlayerId);
        return true;
    }

    // ---------- Host only ----------

    public string GetPlayerId(ulong clientId) =>
        playerIdsByClient.TryGetValue(clientId, out string playerId) ? playerId : null;

    // Runs on the host for every join request, including the host's own.
    private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
                                   NetworkManager.ConnectionApprovalResponse response)
    {
        string playerId = request.Payload != null && request.Payload.Length > 0
            ? Encoding.UTF8.GetString(request.Payload)
            : "";

        if (playerId.Length == 0 || playerId.Length > 64)
        {
            Reject(request, response, "No valid player ID was sent");
            return;
        }

        if (playerIdsByClient.ContainsValue(playerId))
        {
            Reject(request, response, "That player is already in this world");
            return;
        }

        playerIdsByClient[request.ClientNetworkId] = playerId;
        response.Approved = true;
        response.CreatePlayerObject = true;
        Debug.Log($"[Connection] Client {request.ClientNetworkId} is player {playerId}");
    }

    private static void Reject(NetworkManager.ConnectionApprovalRequest request,
                               NetworkManager.ConnectionApprovalResponse response, string reason)
    {
        response.Approved = false;
        response.Reason = reason;
        Debug.LogWarning($"[Connection] Rejected client {request.ClientNetworkId}: {reason}");
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (nm.IsServer)
        {
            playerIdsByClient.Remove(clientId);
        }
        else if (clientId == nm.LocalClientId && !string.IsNullOrEmpty(nm.DisconnectReason))
        {
            // On the client: say why the host turned us away.
            Debug.LogWarning($"[Connection] Disconnected: {nm.DisconnectReason}");
        }
    }
}
