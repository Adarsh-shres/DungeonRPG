using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class InteractionPrompt : MonoBehaviour
{
    [SerializeField] private CanvasGroup promptGroup;
    [SerializeField] private GameObject keycap;
    [SerializeField] private TMP_Text actionText;
    [SerializeField] private TMP_Text hintText;
    [SerializeField, Min(0f)] private float fadeSeconds = 0.14f;

    private bool visible;

    private void OnEnable()
    {
        visible = false;
        if (promptGroup != null) promptGroup.alpha = 0f;
    }

    public void Show(Interactable target)
    {
        visible = target != null;
        if (!visible) return;

        keycap.SetActive(target.CanInteract);
        actionText.text = target.ActionText;
        string hint = target.Hint;
        hintText.text = hint;
        hintText.gameObject.SetActive(!string.IsNullOrEmpty(hint));
    }

    private void LateUpdate()
    {
        if (promptGroup == null) return;

        float targetAlpha = visible ? 1f : 0f;
        promptGroup.alpha = fadeSeconds > 0f
            ? Mathf.MoveTowards(promptGroup.alpha, targetAlpha, Time.unscaledDeltaTime / fadeSeconds)
            : targetAlpha;
    }
}
