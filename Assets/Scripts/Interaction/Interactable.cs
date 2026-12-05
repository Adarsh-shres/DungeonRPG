using UnityEngine;

public abstract class Interactable : MonoBehaviour
{
    [SerializeField] private string displayName;

    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? gameObject.name : displayName;
    public abstract string ActionText { get; }
    public abstract bool CanInteract { get; }
    public virtual string Hint => string.Empty;
    public virtual bool IsLocked => false;
    public abstract void Interact();
}
