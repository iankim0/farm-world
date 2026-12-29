using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using UnityEngine;

public class SaveManager : NetworkBehaviour
{
    public static string SavePath => Path.Combine(Application.persistentDataPath, "world.json");

    // Set in Awake (not on spawn), because the host's player can spawn before this object does.
    public static SaveManager Instance { get; private set; }

    [SerializeField] private float autosaveInterval = 30f;

    private bool isHostSession;
    private bool loaded;
    private bool saveRequested;
    private float autosaveTimer;

    // The save file as read from disk, read once per session the first time anyone needs it.
    private bool fileRead;
    private WorldSaveData fileData;

    // Every known player's inventory, by permanent player ID. Includes players who are OFFLINE,
    // so saving while only one of you is online never erases the other player's items.
    private readonly Dictionary<string, List<SlotSaveData>> playerSlots = new();

    private void Awake()
    {
        Instance = this;
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    // Called right before hosting or joining, so nothing carries over from a previous session.
    public void ResetSession()
    {
        StopAllCoroutines();
        isHostSession = false;
        loaded = false;
        saveRequested = false;
        autosaveTimer = 0f;
        fileRead = false;
        fileData = null;
        playerSlots.Clear();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        // Remembered separately, because during shutdown IsServer may already be false.
        isHostSession = true;
        GameClock.NewDayStarted += OnNewDay;
        StartCoroutine(ApplyNextFrame());
    }

    public override void OnNetworkDespawn()
    {
        GameClock.NewDayStarted -= OnNewDay;
    }

    private IEnumerator ApplyNextFrame()
    {
        // Wait one frame so the clock and every plot have finished spawning.
        yield return null;
        ApplyWorld();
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

    // ---------- Players (host only) ----------

    // The saved inventory for this player, or null if they've never played in this world.
    public List<SlotSaveData> GetPlayerSlots(string playerId)
    {
        EnsureFileRead();
        return playerSlots.TryGetValue(playerId, out var slots) ? slots : null;
    }

    // Remember a player's inventory, e.g. when they leave mid session.
    public void StorePlayer(string playerId, List<SlotSaveData> slots)
    {
        if (string.IsNullOrEmpty(playerId)) return;
        EnsureFileRead();
        playerSlots[playerId] = slots;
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

        Debug.Log($"[Save] Saved {save.plots.Count} plots and {save.players.Count} players to {SavePath}");
    }

    private WorldSaveData Capture()
    {
        var save = new WorldSaveData();

        if (GameClock.Instance != null)
            save.worldMinutes = GameClock.Instance.TotalMinutes;

        foreach (FarmPlot plot in FindObjectsByType<FarmPlot>())
            save.plots.Add(plot.CaptureState());

        // Online players: take a fresh snapshot.
        foreach (PlayerInventory inventory in FindObjectsByType<PlayerInventory>())
        {
            if (inventory.IsSpawned && !string.IsNullOrEmpty(inventory.PlayerId))
                StorePlayer(inventory.PlayerId, inventory.CaptureSlots());
        }

        // Everyone we know about, online or not.
        foreach (var pair in playerSlots)
            save.players.Add(new PlayerSaveData { playerId = pair.Key, slots = pair.Value });

        return save;
    }

    // ---------- Loading ----------

    // Reads the file into memory once per session. Safe to call from anywhere, any number of times.
    private void EnsureFileRead()
    {
        if (fileRead) return;
        fileRead = true;
        fileData = null;
        playerSlots.Clear();

        if (!File.Exists(SavePath))
        {
            Debug.Log("[Save] No save file yet, starting a new world");
            return;
        }

        try
        {
            fileData = JsonUtility.FromJson<WorldSaveData>(File.ReadAllText(SavePath));
            if (fileData == null) throw new Exception("file was empty");
        }
        catch (Exception e)
        {
            // Never silently overwrite a save we couldn't read. Copy it aside so it can be inspected.
            string brokenPath = SavePath + ".corrupt";
            File.Copy(SavePath, brokenPath, true);
            Debug.LogError($"[Save] Could not read save ({e.Message}). Copied it to {brokenPath} and starting a new world.");
            fileData = null;
            return;
        }

        if (fileData.players != null)
        {
            foreach (PlayerSaveData p in fileData.players)
            {
                if (!string.IsNullOrEmpty(p.playerId))
                    playerSlots[p.playerId] = p.slots ?? new List<SlotSaveData>();
            }
        }
    }

    // Puts the clock and plots back the way the file says.
    private void ApplyWorld()
    {
        EnsureFileRead();
        if (fileData == null) return;

        if (GameClock.Instance != null)
            GameClock.Instance.SetTotalMinutes(fileData.worldMinutes);

        // Look up plots by their grid cell.
        var plotsByCell = new Dictionary<Vector2Int, FarmPlot>();
        foreach (FarmPlot plot in FindObjectsByType<FarmPlot>())
        {
            if (plotsByCell.ContainsKey(plot.Cell))
                Debug.LogError($"[Save] Two plots share cell {plot.Cell}. Move one so each plot has its own whole number position.");
            plotsByCell[plot.Cell] = plot;
        }

        foreach (PlotSaveData p in fileData.plots)
        {
            if (plotsByCell.TryGetValue(new Vector2Int(p.x, p.y), out FarmPlot plot))
                plot.RestoreState(p);
            else
                Debug.LogWarning($"[Save] Save has a plot at ({p.x}, {p.y}) but the scene doesn't, skipping it");
        }

        Debug.Log($"[Save] Loaded {fileData.plots.Count} plots and {playerSlots.Count} players from {SavePath}");
    }
}
