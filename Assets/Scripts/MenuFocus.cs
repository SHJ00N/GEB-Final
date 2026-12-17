using UnityEngine;
using UnityEngine.EventSystems;

// Share the same selection highlight between mouse and keyboard navigation.
[RequireComponent(typeof(UnityEngine.UI.Button))]
public sealed class MenuFocus : MonoBehaviour, IPointerEnterHandler
{
    public void OnPointerEnter(PointerEventData eventData)
    {
        GetComponent<UnityEngine.UI.Button>().Select();
    }
}
