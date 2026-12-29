using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Farm/Item Database")]
public class ItemDatabase : ScriptableObject
{
    [SerializeField] private ItemData[] items;

    private static ItemDatabase instance;

    // Loaded from Assets/Resources/ItemDatabase, so any script can reach it.
    public static ItemDatabase Instance
    {
        get
        {
            if (instance == null) instance = Resources.Load<ItemDatabase>("ItemDatabase");
            return instance;
        }
    }

    public ItemData Get(int id)
    {
        if (id < 0 || id >= items.Length) return null;
        return items[id];
    }

    public int IndexOf(ItemData item) => Array.IndexOf(items, item);
    public int IndexOfId(string id) => Array.FindIndex(items, i => i != null && i.id == id);
}