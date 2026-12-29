using System.IO;
using Unity.Netcode;
using UnityEngine;

public class NetworkDebugUI : MonoBehaviour
{
    private string joinCodeInput = "";

    private void OnGUI()
    {
        var nm = NetworkManager.Singleton;

        // The NetworkManager can be missing for a moment after a disconnect.
        // Check before BeginArea so a layout block is never left open.
        if (nm == null) return;

        GUILayout.BeginArea(new Rect(10, 10, 280, 360));

        DrawIdentity();

        if (!nm.IsClient && !nm.IsServer)
        {
            var connection = ConnectionHandler.Instance;
            bool ready = PlayerIdentity.CurrentStatus == PlayerIdentity.Status.SignedIn
                         && connection != null && !connection.IsBusy;

            // Buttons only work once we know who we are, and not while talking to Relay.
            GUI.enabled = ready;

            GUILayout.Label("Online (Relay)");
            if (GUILayout.Button("Host online")) _ = connection.StartHostWithRelay();

            GUILayout.BeginHorizontal();
            joinCodeInput = GUILayout.TextField(joinCodeInput, 12, GUILayout.Width(120));
            if (GUILayout.Button("Join with code")) _ = connection.StartClientWithRelay(joinCodeInput);
            GUILayout.EndHorizontal();

            GUILayout.Label("This computer only");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Host local")) connection.StartHost();
            if (GUILayout.Button("Join local")) connection.StartClient();
            GUILayout.EndHorizontal();

            GUI.enabled = true;

            if (connection != null && connection.IsBusy)
                GUILayout.Label("Contacting Relay...");
            if (connection != null && !string.IsNullOrEmpty(connection.LastError))
                GUILayout.Label(connection.LastError);

            if (connection == null)
                GUILayout.Label("Add ConnectionHandler to the NetworkManager");

            if (GUILayout.Button("Delete save"))
            {
                if (File.Exists(SaveManager.SavePath)) File.Delete(SaveManager.SavePath);
                Debug.Log("[Save] Save deleted");
            }
        }
        else
        {
            GUILayout.Label(nm.IsHost ? "Mode: Host" : "Mode: Client");
            GUILayout.Label($"My client ID: {nm.LocalClientId}");

            string code = ConnectionHandler.Instance != null ? ConnectionHandler.Instance.JoinCode : null;
            if (nm.IsHost && !string.IsNullOrEmpty(code))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Join code: {code}");
                if (GUILayout.Button("Copy", GUILayout.Width(60))) GUIUtility.systemCopyBuffer = code;
                GUILayout.EndHorizontal();
            }

            if (GUILayout.Button("Disconnect"))
            {
                // The host saves before leaving so nothing is lost.
                if (nm.IsServer) SaveNow();
                nm.Shutdown();
            }

            if (nm.IsServer && GameClock.Instance != null && GUILayout.Button("Skip to next morning"))
                GameClock.Instance.SkipToNextMorning();

            if (nm.IsServer && GUILayout.Button("Save now"))
                SaveNow();
        }

        GUILayout.EndArea();
    }

    private static void DrawIdentity()
    {
        switch (PlayerIdentity.CurrentStatus)
        {
            case PlayerIdentity.Status.SignedIn:
                GUILayout.Label($"Player: {Shorten(PlayerIdentity.PlayerId)} ({PlayerIdentity.Profile})");
                break;
            case PlayerIdentity.Status.Failed:
                GUILayout.Label($"Sign in failed: {PlayerIdentity.Error}");
                break;
            case PlayerIdentity.Status.NotStarted:
                GUILayout.Label("Add PlayerIdentity to the scene");
                break;
            default:
                GUILayout.Label("Signing in...");
                break;
        }
    }

    private static string Shorten(string id) => id != null && id.Length > 8 ? id.Substring(0, 8) + "…" : id;

    private static void SaveNow()
    {
        if (SaveManager.Instance != null) SaveManager.Instance.Save();
    }
}
