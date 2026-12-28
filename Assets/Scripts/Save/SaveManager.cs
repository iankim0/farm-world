using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using UnityEngine;

public class SaveManager : NetworkBehaviour
{
    public static string SavePath => Path.Combine(Application.persistentDataPath, "world.json");

    [SerializeField] private float autosaveInterval = 30f;

    private bool isHostSession;
    private bool loaded;
    private bool saveRequested;
    private float autosaveTimer;

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        // Remembered separately, because during shutdown IsServer may already be false.
        isHostSession = true;
        GameClock.NewDayStarted += OnNewDay;
        StartCoroutine(LoadNextFrame());
    }

    public override void OnNetworkDespawn()
    {
        GameClock.NewDayStarted -= OnNewDay;
    }

    private IEnumerator LoadNextFrame()
    {
        // Wait one frame so the clock and every plot have finished spawning.
        yield return null;
        Load();
        loaded = true;
    }

    private void Update()
    {
        if (!loaded) return;

        autosaveTimer += Time.deltaTime;
        if (autosaveTimer >= autosaveInterval || saveRequested)
        {
            autosaveTimer = 0f;
            saveRequested = false;
            Save();
        }
    }

    // Save on the NEXT frame, after every plot has finished its overnight growth.
    private void OnNewDay(int day) => saveRequested = true;

    // Fires when the app quits, including when you stop Play mode in the editor.
    private void OnApplicationQuit()
    {
        if (isHostSession && loaded) Save();
    }

    // ---------- Saving ----------

    public void Save()
    {
        if (!isHostSession || !loaded) return;

        WorldSaveData save = Capture();
        string json = JsonUtility.ToJson(save, true);

        // Write to a temporary file, then swap it in. If the game dies mid write,
        // the previous save is still intact instead of half written.
        string tempPath = SavePath + ".tmp";
        File.WriteAllText(tempPath, json);

        if (File.Exists(SavePath)) File.Replace(tempPath, SavePath, null);
        else File.Move(tempPath, SavePath);

        Debug.Log($"[Save] Saved {save.plots.Count} plots to {SavePath}");
    }

    private WorldSaveData Capture()
    {
        var save = new WorldSaveData();

        if (GameClock.Instance != null)
            save.worldMinutes = GameClock.Instance.TotalMinutes;

        foreach (FarmPlot plot in FindObjectsByType<FarmPlot>())
            save.plots.Add(plot.CaptureState());

        return save;
    }

    // ---------- Loading ----------

    private void Load()
    {
        if (!File.Exists(SavePath))
        {
            Debug.Log("[Save] No save file yet, starting a new world");
            return;
        }

        WorldSaveData save;
        try
        {
            save = JsonUtility.FromJson<WorldSaveData>(File.ReadAllText(SavePath));
            if (save == null) throw new Exception("file was empty");
        }
        catch (Exception e)
        {
            // Never silently overwrite a save we couldn't read. Copy it aside so it can be inspected.
            string brokenPath = SavePath + ".corrupt";
            File.Copy(SavePath, brokenPath, true);
            Debug.LogError($"[Save] Could not read save ({e.Message}). Copied it to {brokenPath} and starting a new world.");
            return;
        }

        if (GameClock.Instance != null)
            GameClock.Instance.SetTotalMinutes(save.worldMinutes);

        // Look up plots by their grid cell.
        var plotsByCell = new Dictionary<Vector2Int, FarmPlot>();
        foreach (FarmPlot plot in FindObjectsByType<FarmPlot>())
        {
            if (plotsByCell.ContainsKey(plot.Cell))
                Debug.LogError($"[Save] Two plots share cell {plot.Cell}. Move one so each plot has its own whole number position.");
            plotsByCell[plot.Cell] = plot;
        }

        foreach (PlotSaveData p in save.plots)
        {
            if (plotsByCell.TryGetValue(new Vector2Int(p.x, p.y), out FarmPlot plot))
                plot.RestoreState(p);
            else
                Debug.LogWarning($"[Save] Save has a plot at ({p.x}, {p.y}) but the scene doesn't, skipping it");
        }

        Debug.Log($"[Save] Loaded {save.plots.Count} plots from {SavePath}");
    }
}
