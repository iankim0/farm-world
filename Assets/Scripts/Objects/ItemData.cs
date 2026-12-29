using UnityEngine;

public enum ItemType
{
    Seed,
    Crop,
    Tool
}

public enum ToolType
{
    None,
    Hoe,
    WateringCan
}

[CreateAssetMenu(menuName = "Farm/Item")]
public class ItemData : ScriptableObject
{
    [Tooltip("Permanent ID used in save files. Never change it once saves exist.")]
    public string id = "";

    public string displayName = "New Item";
    public ItemType type;
    [Min(1)] public int maxStack = 99;

    [Header("Icon (placeholder)")]
    public Sprite icon;
    public Color iconTint = Color.white;

    [Header("Seeds only")]
    public CropData plantsCrop;

    [Header("Tools only")]
    public ToolType tool;
}