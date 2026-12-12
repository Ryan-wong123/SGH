using UnityEngine; // Imports Unity engine types such as MonoBehaviour, GameObject, Cursor, Time, and Debug.
using Photon.Pun; // Imports Photon networking types such as MonoBehaviourPun, PhotonNetwork, and PunRPC.
using System.Collections; // Imports IEnumerator for Unity coroutines.
using TMPro; // Imports TextMeshProUGUI for warning message text.

public class PuzzleTrigger : MonoBehaviourPun, IInteractable, IHighlightable // Defines a networked puzzle trigger that can be interacted with and highlighted.
{ // Opens the PuzzleTrigger class body.
    [Header("Refs")] // Groups object reference fields in the Inspector.
    [SerializeField] private PuzzleStateManager puzzleStateManager; // Stores the manager that opens and tracks the current puzzle stage.
    [SerializeField] private ClueUI clueUI; // Stores an optional clue UI reference, while ClueUI.Instance can be used as fallback.

    [Header("Clue Selection")] // Groups clue selection fields in the Inspector.
    [SerializeField] private string clueId; // Stores the clue ID defined in ClueUI.clues.

    [Header("Clue Flow")] // Groups clue flow fields in the Inspector.
    [Tooltip("If true, show the clue page first (if clueId exists). If false, open puzzle immediately.")] // Explains how the clue-first toggle behaves.
    [SerializeField] private bool startWithClue = true; // Stores whether interaction should show a clue before opening the puzzle.
    [SerializeField] private bool restrictToStage; // Prevents this world trigger from opening a different puzzle stage.
    [SerializeField] private PuzzleStateManager.PuzzleStage requiredStage = PuzzleStateManager.PuzzleStage.Puzzle1; // Identifies the stage this trigger belongs to.

    [Header("Settings")] // Groups general trigger settings in the Inspector.
    [Tooltip("If true, this trigger will NOT be destroyed after puzzle completion.")] // Explains the completion lifetime setting.
    public bool dontDestroyOnCompletion = false; // Stores whether this trigger should remain after the puzzle is completed.

    private HighlightEffect highlightEffect; // Caches the highlight effect used by the highlight interface methods.

    // Track if this clue was already shown (per client; master decides the broadcast) // Explains the clueAlreadyViewed flag.
    private bool clueAlreadyViewed = false; // Tracks whether this clue has already been shown for the current client/session path.

    [Header("UI Feedback")] // Groups blocked-attempt UI feedback fields in the Inspector.
    [SerializeField] private GameObject alreadyPlayedImage; // Stores the UI object shown when the puzzle cannot be attempted.
    [SerializeField] private TextMeshProUGUI warningMessage; // Stores the text element used to display the blocked-attempt reason.
    [SerializeField] private float showDuration = 2f; // Stores how many seconds the feedback UI should remain visible.

    private void Awake() // Runs Unity initialization before the first frame.
    { // Opens the Awake method body.
        gameObject.layer = LayerMask.NameToLayer("Interactable"); // Places this trigger on the Interactable layer for raycast detection.
        highlightEffect = GetComponent<HighlightEffect>(); // Finds the optional highlight effect on this trigger.

        if(alreadyPlayedImage != null) // Checks whether the blocked-attempt UI object is assigned.
        { // Opens the assigned-feedback-image block.
            alreadyPlayedImage.SetActive(false); // Hides the blocked-attempt UI at startup.
        } // Closes the assigned-feedback-image block.

    } // Closes the Awake method body.

    // IInteractable // Marks the start of the IInteractable implementation.
    public void Interact() // Handles the player interaction with this puzzle trigger.
    { // Opens the Interact method body.
        if (puzzleStateManager == null) // Checks whether the required puzzle state manager is missing.
        { // Opens the missing-manager block.
            Debug.LogWarning("PuzzleTrigger: PuzzleStateManager is not assigned."); // Logs a warning so the scene setup issue is visible.
            return; // Stops interaction because the puzzle cannot open without a manager.
        } // Closes the missing-manager block.

        if (!IsCurrentStage() || puzzleStateManager.IsCurrentPanelOpen()) return;

        if (!puzzleStateManager.TryBeginAttempt(this, out string reason))
        {
            // An online request waits for the room property confirmation without a warning.
            if (!string.IsNullOrEmpty(reason)) ShowAlreadyPlayedUI(reason);
            return;
        }

        // Only offline starts and local re-entry return synchronously.
        PresentAttempt(puzzleStateManager.AttemptOwner, PhotonNetwork.OfflineMode && NeedsClue);
    }

    internal bool CanStartFor(PuzzleStateManager manager) => puzzleStateManager == manager && IsCurrentStage();
    internal bool NeedsClue => startWithClue && !string.IsNullOrWhiteSpace(clueId) && !clueAlreadyViewed;

    internal void PresentAttempt(int owner, bool showClue)
    {
        if (!showClue)
        {
            OpenPuzzle(owner);
            return;
        }

        clueAlreadyViewed = true;
        var ui = clueUI != null ? clueUI : ClueUI.Instance;
        if (ui != null && ui.HasClueId(clueId))
        {
            var stage = puzzleStateManager.CurrentStage;
            ui.ShowById(clueId, onClosed: () =>
            {
                if (puzzleStateManager.CurrentStage == stage && puzzleStateManager.AttemptOwner == owner)
                    OpenPuzzle(owner);
            });
            return;
        }

        Debug.LogWarning($"[PuzzleTrigger] ClueUI missing or clue id not found: '{clueId}'");
        OpenPuzzle(owner);
    }

    private void OpenPuzzle(int submitOwnerActorNumber = -1) // Opens the current puzzle stage panel for the given submit owner.
    { // Opens the OpenPuzzle method body.
        Cursor.lockState = CursorLockMode.None; // Unlocks the cursor for UI interaction.
        Cursor.visible = true; // Shows the cursor while the puzzle UI is open.
        puzzleStateManager.OpenCurrentStagePanel(submitOwnerActorNumber); // Delegates opening the current puzzle stage to the puzzle state manager.
    } // Closes the OpenPuzzle method body.

    private bool IsCurrentStage() => !restrictToStage || (puzzleStateManager != null && puzzleStateManager.CurrentStage == requiredStage);

    public string GetInteractionPrompt() => IsCurrentStage() ? "Press E to start puzzle" : string.Empty; // Hides the prompt until this trigger's stage.

    // IHighlightable // Marks the start of the IHighlightable implementation.
    public void Highlight() { if (IsCurrentStage()) highlightEffect?.Highlight(); } // Highlights only a currently usable puzzle trigger.
    public void Unhighlight() => highlightEffect?.Unhighlight(); // Turns off the highlight effect if it exists.

    public void ClosePuzzle() // Closes puzzle UI mode and restores gameplay cursor state.
    { // Opens the ClosePuzzle method body.
        Time.timeScale = 1f; // Restores normal game time.
        Cursor.lockState = CursorLockMode.Locked; // Locks the cursor back to the game view.
        Cursor.visible = false; // Hides the cursor after closing the puzzle.
    } // Closes the ClosePuzzle method body.


    private void ShowAlreadyPlayedUI(string message) // Shows temporary feedback when the puzzle cannot be attempted.
    { // Opens the already-played UI method body.
        if (alreadyPlayedImage == null) return; // Stops if the feedback UI object is not assigned.

        StopAllCoroutines(); // Stops any existing temporary feedback coroutine.
        StartCoroutine(ShowImageTemporarily(message)); // Starts a fresh feedback display coroutine.
    } // Closes the already-played UI method body.

    private IEnumerator ShowImageTemporarily(string message) // Shows the blocked-attempt UI for a limited time.
    { // Opens the temporary image coroutine body.
        alreadyPlayedImage.SetActive(true); // Shows the blocked-attempt UI object.
        warningMessage.text = message; // Displays the blocked-attempt reason text.
        yield return new WaitForSecondsRealtime(showDuration); // Hides the warning even while a clue pauses scaled game time.
        alreadyPlayedImage.SetActive(false); // Hides the blocked-attempt UI object.
    } // Closes the temporary image coroutine body.
} // Closes the PuzzleTrigger class body.
