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

        countLabel.text = item != null && count > 1 ? count.ToString() : "";
        selectedHighlight.SetActive(selected);
    }
}