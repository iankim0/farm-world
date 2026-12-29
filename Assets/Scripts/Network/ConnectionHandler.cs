using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

// Lives on the NetworkManager. Sends this player's permanent ID when connecting,
// and (on the host) checks every join request and remembers which client is which player.
[RequireComponent(typeof(NetworkManager))]
public class ConnectionHandler : MonoBehaviour
{
    public static ConnectionHandler Instance { get; private set; }

    // The other player (we only ever have 2).
    private const int MaxOtherPlayers = 1;

    // "dtls" means the traffic through the relay is encrypted.
    private const string RelayConnectionType = "dtls";

    private NetworkManager nm;
    private UnityTransport transport;

    // True while talking to the Relay service, so buttons can't be pressed twice.
    public bool IsBusy { get; private set; }

    // The code the other player types to join. Only set while hosting through Relay.
    public string JoinCode { get; private set; }

    public string LastError { get; private set; }

    // Host only: network client ID (changes every session) -> permanent player ID.
    private readonly Dictionary<ulong, string> playerIdsByClient = new();

    private void Awake()
    {
        Instance = this;
        nm = GetComponent<NetworkManager>();
        transport = GetComponent<UnityTransport>();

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

    // ---------- Starting a session through Relay (over the internet) ----------

    // Reserves a spot on a relay server, gets a join code for it, then hosts.
    // Returns the join code, or null if something failed (see LastError).
    public async Task<string> StartHostWithRelay()
    {
        if (!PrepareToConnect()) return null;

        IsBusy = true;
        try
        {
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(MaxOtherPlayers);
            string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

            transport.SetRelayServerData(allocation.ToRelayServerData(RelayConnectionType));
            if (!nm.StartHost())
            {
                Fail("Netcode refused to start hosting");
                return null;
            }

            JoinCode = code;
            Debug.Log($"[Relay] Hosting. Join code: {code} (relay region {allocation.Region})");
            return code;
        }
        catch (Exception e)
        {
            Fail($"Could not host through Relay: {e.Message}");
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Looks up the host's relay spot from the join code, then joins it.
    public async Task<bool> StartClientWithRelay(string joinCode)
    {
        joinCode = joinCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(joinCode))
        {
            Fail("Type the host's join code first");
            return false;
        }

        if (!PrepareToConnect()) return false;

        IsBusy = true;
        try
        {
            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(joinCode);

            transport.SetRelayServerData(allocation.ToRelayServerData(RelayConnectionType));
            if (!nm.StartClient())
            {
                Fail("Netcode refused to start the client");
                return false;
            }

            Debug.Log($"[Relay] Joining with code {joinCode}");
            return true;
        }
        catch (Exception e)
        {
            Fail($"Could not join code {joinCode}: {e.Message}");
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---------- Starting a session on this computer (no Relay) ----------

    // Still handy for quick tests in Multiplayer Play Mode without using the internet.
    public bool StartHost()
    {
        if (!PrepareToConnect()) return false;
        UseDirectConnection();
        return nm.StartHost();
    }

    public bool StartClient()
    {
        if (!PrepareToConnect()) return false;
        UseDirectConnection();
        return nm.StartClient();
    }

    // Switches the transport back from Relay to a plain address (the one set in the Inspector).
    private void UseDirectConnection()
    {
        var data = transport.ConnectionData;
        transport.SetConnectionData(data.Address, data.Port, data.ServerListenAddress);
    }

    // ---------- Shared ----------

    private bool PrepareToConnect()
    {
        LastError = null;
        JoinCode = null;

        if (IsBusy) return false;

        if (PlayerIdentity.CurrentStatus != PlayerIdentity.Status.SignedIn)
        {
            Fail("Can't connect before signing in");
            return false;
        }

        if (transport == null)
        {
            Fail("The NetworkManager has no UnityTransport component");
            return false;
        }

        playerIdsByClient.Clear();
        if (SaveManager.Instance != null) SaveManager.Instance.ResetSession();

        // This travels with the join request and arrives in ApproveConnection on the host.
        nm.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(PlayerIdentity.PlayerId);
        return true;
    }

    private void Fail(string message)
    {
        LastError = message;
        Debug.LogWarning($"[Connection] {message}");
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
        else if (clientId == nm.LocalClientId)
        {
            // On the client: say why we were disconnected (rejected, host left, ...).
            string reason = string.IsNullOrEmpty(nm.DisconnectReason) ? "Lost connection to the host" : nm.DisconnectReason;
            Fail($"Disconnected: {reason}");
        }
    }
}
