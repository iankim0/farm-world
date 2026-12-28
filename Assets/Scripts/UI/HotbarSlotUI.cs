using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HotbarSlotUI : MonoBehaviour
{
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text countLabel;
    [SerializeField] private GameObject selectedHighlight;

    public void Show(ItemData item, int count, bool selected)
    {
        icon.enabled = item != null;
        if (item != null)
        {
            icon.sprite = item.icon;
            icon.color = item.iconTint;
        }
        bool showCount = item != null && item.maxStack > 1 && count > 0;
        countLabel.text = showCount ? count.ToString() : "";
        selectedHighlight.SetActive(selected);
    }
}