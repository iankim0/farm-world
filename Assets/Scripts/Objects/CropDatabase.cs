using UnityEngine;
using System;

[CreateAssetMenu(menuName = "Farm/Crop Database")]
public class CropDatabase : ScriptableObject
{
    [SerializeField] private CropData[] crops;
    public int IndexOf(CropData crop) => Array.IndexOf(crops, crop);
    public int IndexOfId(string id) => Array.FindIndex(crops, c => c != null && c.id == id);
    public CropData Get(int id)
    {
        if (id < 0 || id >= crops.Length) return null;
        return crops[id];
    }
}