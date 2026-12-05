using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class InteractionPrompt : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private GameObject keycap;
    [SerializeField] private TMP_Text objectName;
    [SerializeField] private TMP_Text actionText;
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private Color actionColor = new Color32(239, 230, 213, 255);
    [SerializeField] private Color lockedColor = new Color32(198, 165, 101, 255);

    public void Show(Interactable target)
    {
        if (panel == null) return;
        panel.SetActive(target != null);
        if (target == null) return;

        objectName.text = target.DisplayName.ToUpperInvariant();
        keycap.SetActive(target.CanInteract);
        actionText.text = target.ActionText;
        actionText.color = target.IsLocked ? lockedColor : actionColor;
        hintText.text = target.Hint;
        hintText.gameObject.SetActive(!string.IsNullOrEmpty(target.Hint));
    }
}
