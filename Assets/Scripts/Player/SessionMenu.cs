using UnityEngine;
using UnityEngine.EventSystems;
using Button = UnityEngine.UI.Button;

// Stays enabled when death disables the movement controller.
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(PlayerController))]
[DisallowMultipleComponent]
public sealed class SessionMenu : MonoBehaviour
{
    [SerializeField] private GameObject deathPanel;
    [SerializeField] private Button restart;
    [SerializeField] private GameObject confirmation;
    [SerializeField] private Button yes;
    [SerializeField] private Button no;
    [SerializeField] private GameObject vitals;

    private PlayerController player;
    private bool dead;
    private bool confirming;
    private float previousTimeScale;
    private int closedFrame = -1;
    internal bool BlocksInput => confirming || dead || Time.frameCount == closedFrame;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        restart.onClick.AddListener(() => Return(false));
        yes.onClick.AddListener(() => Return(true));
        no.onClick.AddListener(Cancel);
    }

    private void Update()
    {
        if (player.AtTitle)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
            ToggleConfirmation();

        if ((confirming || dead) && EventSystem.current != null &&
            EventSystem.current.currentSelectedGameObject == null)
            (confirming ? no : restart).Select();
    }

    internal void ShowDeath()
    {
        dead = true;
        player.SetCursorLock(false);
        vitals.SetActive(false);
        if (!confirming)
        {
            deathPanel.SetActive(true);
            restart.Select();
        }
    }

    private void ToggleConfirmation()
    {
        if (confirming)
        {
            Cancel();
            return;
        }

        confirming = true;
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
        player.SetCursorLock(false);
        vitals.SetActive(false);
        deathPanel.SetActive(false);
        confirmation.SetActive(true);
        no.Select();
    }

    private void Cancel()
    {
        CloseConfirmation();
        if (dead)
            ShowDeath();
        else
        {
            vitals.SetActive(true);
            player.SetCursorLock(true);
        }
    }

    private void CloseConfirmation()
    {
        if (!confirming)
            return;
        confirming = false;
        closedFrame = Time.frameCount;
        Time.timeScale = previousTimeScale;
        if (confirmation != null)
            confirmation.SetActive(false);
    }

    private void Return(bool showTitle)
    {
        CloseConfirmation();
        dead = false;
        closedFrame = Time.frameCount;
        deathPanel.SetActive(false);
        player.ReturnToCheckpoint(showTitle);
        vitals.SetActive(!player.AtTitle);
    }

    private void OnDisable() => CloseConfirmation();
}
