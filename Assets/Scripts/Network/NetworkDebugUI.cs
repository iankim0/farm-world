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

        GUILayout.BeginArea(new Rect(10, 10, 200, 220));

        if (!nm.IsClient && !nm.IsServer)
        {
            if (GUILayout.Button("Host")) nm.StartHost();
            if (GUILayout.Button("Join")) nm.StartClient();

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

    private static void SaveNow()
    {
        var saveManager = FindAnyObjectByType<SaveManager>();
        if (saveManager != null) saveManager.Save();
    }
}
