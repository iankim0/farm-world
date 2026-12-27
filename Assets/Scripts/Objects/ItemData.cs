using UnityEngine;

public enum ItemType
{
    Seed,
    Crop,
    Tool
}

[CreateAssetMenu(menuName = "Farm/Item")]
public class ItemData : ScriptableObject
{
    public string displayName = "New Item";
    public ItemType type;
    [Min(1)] public int maxStack = 99;

    [Header("Icon (placeholder)")]
    public Sprite icon;
    public Color iconTint = Color.white;

    [Header("Seeds only")]
    public CropData plantsCrop;
}