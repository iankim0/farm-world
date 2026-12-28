using UnityEngine;

[CreateAssetMenu(menuName = "Farm/Crop Data")]
public class CropData : ScriptableObject
{
    [Tooltip("Permanent ID used in save files. Never change it once saves exist.")]
    public string id = "";

    public string displayName = "Turnip";
    [Min(1)] public int daysToGrow = 3;

    [Header("Harvest")]
    public ItemData harvestItem;
    [Min(1)] public int harvestAmount = 1;

    // Placeholder visuals until there's real art.
    public Color growingColor = new(0.4f, 0.8f, 0.3f);
    public Color ripeColor = new(0.9f, 0.5f, 0.2f);
}