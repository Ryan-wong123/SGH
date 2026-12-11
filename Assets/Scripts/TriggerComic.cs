using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using TMPro; // Imports a namespace used by this script.
using UnityEngine; // Imports a namespace used by this script.

public class TriggerComic : MonoBehaviour // Declares this type.
{ // Starts this code block.
    [Header("Assign the UI or Objects to activate")] // Adds a labeled section in the Unity Inspector.
    public GameObject[] objectsToActivate;   // array of objects

    [SerializeField] private PuzzleStateManager.PuzzleStage minimumStage;
    [SerializeField] private SlideshowUI slideshow;

    internal PuzzleStateManager.PuzzleStage MinimumStage => minimumStage;
    private string roomPropertyKey;

    private bool hasActivated = false; // Declares a field, property, or member used by this script.

    [SerializeField] private TextMeshProUGUI textUI = null; // Reference to the TextMeshProUGUI component
    [SerializeField] private string newText; // The new text to display

    private void Awake()
    {
        roomPropertyKey = $"StoryComic_Requested_{(int)minimumStage}";
    }

    private bool IsRequested(Room room)
    {
        return room.CustomProperties.TryGetValue(roomPropertyKey, out object value) && value is true;
    }

    internal void RequestRoomPresentation(Room room)
    {
        if (isActiveAndEnabled && slideshow != null && !IsRequested(room))
            room.SetCustomProperties(new Hashtable { [roomPropertyKey] = true });
    }

    private void Update()
    {
        Room room = PhotonNetwork.CurrentRoom;
        if (hasActivated || room == null || slideshow == null ||
            !IsRequested(room) || slideshow.transform.parent.gameObject.activeInHierarchy ||
            !slideshow.PrepareTriggeredComic())
            return;

        ActivateComic();
    }

    private void OnTriggerEnter(Collider other)
    {
        PuzzleStateManager puzzleState = PuzzleStateManager.Instance;
        if (hasActivated || !other.CompareTag("Player") ||
            puzzleState == null || puzzleState.CurrentStage < minimumStage)
            return;

        Room room = PhotonNetwork.CurrentRoom;
        if (room == null)
        {
            ActivateComic();
            return;
        }

        PhotonView playerView = other.GetComponentInParent<PhotonView>();
        if (playerView != null && playerView.IsMine && !IsRequested(room))
            puzzleState.RequestStoryComic(minimumStage);
    }

    private void ActivateComic()
    {
        hasActivated = true;
        foreach (GameObject obj in objectsToActivate)
        {
            if (obj != null)
                obj.SetActive(true);
        }

        if (textUI != null)
            textUI.text = newText;
    }
} // Ends this code block.
