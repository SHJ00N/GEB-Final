using UnityEngine;
using UnityEngine.EventSystems;
using Button = UnityEngine.UI.Button;

[DisallowMultipleComponent]
public sealed class TitleMenu : MonoBehaviour
{
    [SerializeField] private GameObject vitals;
    [SerializeField] private Button play;
    [SerializeField] private Button controls;
    [SerializeField] private Button quit;
    [SerializeField] private Button back;
    [SerializeField] private GameObject choices;
    [SerializeField] private GameObject keyGuide;

    private System.Action startGame;

    private void Awake()
    {
        play.onClick.AddListener(Play);
        controls.onClick.AddListener(() => ShowControls(true));
        back.onClick.AddListener(() => ShowControls(false));
        quit.onClick.AddListener(Quit);
    }

    internal void Show(System.Action onStart)
    {
        startGame = onStart;
        vitals.SetActive(false);
        gameObject.SetActive(true);
        play.Select();
    }

    private void Update()
    {
        if (keyGuide.activeSelf && Input.GetButtonDown("Cancel"))
            ShowControls(false);

        // A click outside a button clears Unity's keyboard focus.
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
            (keyGuide.activeSelf ? back : play).Select();
    }

    private void ShowControls(bool visible)
    {
        choices.SetActive(!visible);
        keyGuide.SetActive(visible);
        (visible ? back : controls).Select();
    }

    private void Play()
    {
        var begin = startGame;
        Hide();
        begin?.Invoke();
    }

    internal void Hide()
    {
        startGame = null;
        gameObject.SetActive(false);
        vitals.SetActive(true);
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
