using System.IO;
using Unity.Netcode;
using UnityEngine;

public class NetworkDebugUI : MonoBehaviour
{
    private void OnGUI()
    {
        var nm = NetworkManager.Singleton;

        // The NetworkManager can be missing for a moment after a disconnect.
        // Check before BeginArea so a layout block is never left open.
        if (nm == null) return;

        GUILayout.BeginArea(new Rect(10, 10, 260, 260));

        DrawIdentity();

        if (!nm.IsClient && !nm.IsServer)
        {
            var connection = ConnectionHandler.Instance;
            bool ready = PlayerIdentity.CurrentStatus == PlayerIdentity.Status.SignedIn && connection != null;

            // Host and Join only work once we know who we are.
            GUI.enabled = ready;
            if (GUILayout.Button("Host")) connection.StartHost();
            if (GUILayout.Button("Join")) connection.StartClient();
            GUI.enabled = true;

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
