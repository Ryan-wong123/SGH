using UnityEngine; // Gives this script access to Unity engine types like Transform, Camera, Cursor, Input, and CharacterController.
using Photon.Pun; // Gives this script access to Photon networking types like MonoBehaviourPunCallbacks, photonView, and PhotonTransformView.
using System.Collections.Generic;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(CharacterController))] // Makes Unity require a CharacterController component on the same GameObject.
public class PlayerController : MonoBehaviourPunCallbacks // Defines a Photon-aware player controller that can receive Photon callback events.
{ // Starts the PlayerController class body.
    [SerializeField] private float moveSpeed = 5f; // Stores the player's movement speed and exposes it in the Unity Inspector.
    [SerializeField] private float mouseSensitivity = 2f; // Stores how strongly mouse movement rotates the camera and exposes it in the Unity Inspector.
    [SerializeField] private Transform cameraRoot; // Stores the transform that pitches the player camera up and down.
    [SerializeField] private Camera playerCamera; // Stores the local player's camera reference.
    [SerializeField] private float touchLookDegrees = 180f; // Rotation for a swipe equal to the screen's shorter side.
    private MobilePlayerControls mobileControls;
    private SidebarMenuManager sidebar;

    internal static bool UseTouchInput
    {
        get
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorApplication.isRemoteConnected) return true;
#endif
            return Application.isMobilePlatform;
        }
    }

    internal bool CanUseTouchControls => isActiveAndEnabled && photonView.IsMine &&
        Application.isFocused && Time.timeScale > 0f &&
        !SlideshowUI.ShouldSuppressLegacyCloseHandlers() &&
        (PuzzleStateManager.Instance == null || !PuzzleStateManager.Instance.HasOpenPuzzlePanel) &&
        (sidebar == null || !sidebar.HasOpenPopup);

    private CharacterController controller; // Stores the CharacterController used to move the player.
    private Animator animator; // Stores the child Animator used to update walking animation state.

    [SerializeField] private float verticalRotation = 0f; // Stores the current up/down camera rotation and exposes it for debugging in the Inspector.
    private bool cursorUnlocked = false; // Tracks whether the cursor is currently free instead of locked for camera control.
    public static PlayerController Local { get; private set; } // Stores the local player's PlayerController so other scripts can access it safely.
    private void Start() // Runs once when this player object starts.
    { // Starts the Start method body.
        controller = GetComponent<CharacterController>(); // Gets the CharacterController attached to this player object.
        animator = GetComponentInChildren<Animator>(); // Gets the Animator from this object or one of its children.

        if (GetComponent<PlayerTagDisplay>() == null) // Checks whether this player object is missing a PlayerTagDisplay.
        { // Starts the missing-player-tag block.
            gameObject.AddComponent<PlayerTagDisplay>(); // Adds a PlayerTagDisplay so the player can show its name or tag.
        } // Ends the missing-player-tag block.

        if (photonView.IsMine) // Checks whether this player object belongs to the local client.
        { // Starts the local-player setup block.
            Local = this; // Stores this controller as the globally accessible local player controller.
            //fix camera jitter on local player // Notes why PhotonTransformView is disabled for the local player.
            PhotonTransformView photonTransform = GetComponent<PhotonTransformView>(); // Gets the PhotonTransformView used for network transform syncing.
            if (photonTransform != null) // Checks whether a PhotonTransformView exists on this player.
            { // Starts the PhotonTransformView disable block.
                photonTransform.enabled = false; // Disables network smoothing/sync on the local player to prevent local camera jitter.
            } // Ends the PhotonTransformView disable block.

            playerCamera.gameObject.SetActive(true); // Enables the local player's camera.
            if (!UseTouchInput)
            {
                Cursor.lockState = CursorLockMode.Locked;
            }

            // Find the ObjectivePointer in the scene (on your Canvas/UI Manager) // Explains where the objective pointer is expected to live.
            if (ObjectivePointer.Instance != null) // Checks whether an ObjectivePointer singleton exists in the scene.
            { // Starts the objective-pointer setup block.
                ObjectivePointer.Instance.SetPlayer(transform); // Assigns this local player's transform as the objective pointer's tracked player.
                // Assign camera (get the child camera) // Explains how the camera is assigned to the objective pointer.
                ObjectivePointer.Instance.SetCamera(GetComponentInChildren<Camera>() ?? throw new System.Exception("No camera found on local player!")); // Assigns the child camera or throws an error if none exists.
                PuzzleStateManager.Instance?.SyncObjectivePointerToCurrentStage(); // Syncs the objective pointer to the current puzzle stage if the puzzle manager exists.
            } // Ends the objective-pointer setup block.

        } // Ends the local-player setup block.
        else // Runs for player objects owned by other clients.
        { // Starts the remote-player setup block.
            cameraRoot.gameObject.SetActive(false); // Disables other players' cameras so only the local camera renders.
        } // Ends the remote-player setup block.
    } // Ends the Start method body.

    private void Update() // Runs once per frame.
    { // Starts the Update method body.
     
        if (!photonView.IsMine) return; // Only the local avatar can control this client's cursor.

        if (UseTouchInput)
        {
            if (mobileControls == null)
            {
                mobileControls = new MobilePlayerControls();
                Cursor.lockState = CursorLockMode.None;
                sidebar = FindFirstObjectByType<SidebarMenuManager>();
            }

            bool canPlay = CanUseTouchControls;
            mobileControls.ReadTouches(canPlay);
            if (!canPlay)
            {
                animator.SetBool("isWalking", false);
                return;
            }

            HandleCameraLook(mobileControls.LookDelta * touchLookDegrees);
            HandleMovement(mobileControls.Movement);
            return;
        }

        mobileControls?.ReadTouches(false);
        ToggleCursor(); // Checks whether the cursor lock state should be toggled.
        
        if (cursorUnlocked) return; // Stops movement and camera look while the cursor is unlocked.

        HandleMovement(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")));
        HandleCameraLook(new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * mouseSensitivity);
    } // Ends the Update method body.
    void ToggleCursor() // Toggles between locked gameplay cursor mode and unlocked cursor mode.
    { // Starts the ToggleCursor method body.
        if (Input.GetKeyDown(KeyCode.Q)) // Checks whether the player pressed Q this frame.
        { // Starts the Q-key toggle block.
            cursorUnlocked = !cursorUnlocked; // Flips the cursor unlocked state.
        } // Ends the Q-key toggle block.

        if (cursorUnlocked) // Checks whether the cursor should currently be free.
        { // Starts the cursor-unlocked block.
            Cursor.lockState = CursorLockMode.None; // Unlocks the cursor from the game window.
            Cursor.visible = true; // Shows the cursor.
        } // Ends the cursor-unlocked block.
        else // Runs when the cursor should be locked for gameplay.
        { // Starts the cursor-locked block.
            Cursor.lockState = CursorLockMode.Locked; // Locks the cursor to the game window for camera control.
            Cursor.visible = false; // Hides the cursor during gameplay.
        } // Ends the cursor-locked block.
    } // Ends the ToggleCursor method body.


    public override void OnDisable()
    {
        base.OnDisable();
        mobileControls?.ReadTouches(false);
    }

    private void OnDestroy()
    {
        mobileControls?.DestroyCanvas();
        if (Local == this) Local = null;
    }

    internal void SetTouchInteractionAvailable(bool available)
    {
        mobileControls?.SetInteractionAvailable(available);
    }

    internal bool ConsumeTouchInteraction() => mobileControls != null && mobileControls.ConsumeInteraction();

    void HandleMovement(Vector2 input) // Handles movement input and walking animation.
    { // Starts the HandleMovement method body.
        Vector3 forward = cameraRoot.forward; // Gets the camera root's forward direction.
        Vector3 right = cameraRoot.right; // Gets the camera root's right direction.
        forward.y = 0f; // Removes vertical tilt from the forward movement direction.
        right.y = 0f; // Removes vertical tilt from the sideways movement direction.
        forward.Normalize(); // Converts the forward direction to a length of one.
        right.Normalize(); // Converts the right direction to a length of one.

        Vector3 moveDir = (forward * input.y + right * input.x) * moveSpeed; // Builds the final movement direction from input and speed.
        controller.SimpleMove(moveDir); // Moves the CharacterController using Unity's simple gravity-aware movement.

        bool isMoving = moveDir.magnitude > 0.1f; // Checks whether the movement direction is strong enough to count as walking.
        animator.SetBool("isWalking", isMoving); // Updates the Animator's walking parameter.
    } // Ends the HandleMovement method body.

    void HandleCameraLook(Vector2 look) // Applies camera pitch and player yaw.
    { // Starts the HandleCameraLook method body.
        verticalRotation -= look.y; // Adjusts camera pitch opposite the vertical input direction.
        verticalRotation = Mathf.Clamp(verticalRotation, -85f, 85f); // Limits camera pitch so the player cannot look too far up or down.

        cameraRoot.localRotation = Quaternion.Euler(verticalRotation, 0, 0); // Applies the vertical camera rotation to the camera root.
        transform.Rotate(Vector3.up * look.x); // Rotates the whole player left or right around the Y axis.
    } // Ends the HandleCameraLook method body.

    public void ResetCameraView() // Resets the local player's camera pitch back to a neutral view.
    { // Starts the ResetCameraView method body.
        if (!photonView.IsMine) return; // Stops remote player objects from resetting their cameras through this local call.

        verticalRotation = 0f; // Clears the stored vertical camera rotation.
        cameraRoot.localRotation = Quaternion.identity; // Resets the camera root rotation to no local rotation.
    } // Ends the ResetCameraView method body.
} // Ends the PlayerController class body.

// Owned by the local avatar and uses independent finger IDs for movement and look.
internal sealed class MobilePlayerControls
{
    private const int NoFinger = -1;
    private const float JoystickSize = 132f;
    private const float ThumbSize = 40f;
    private const float JoystickRadius = (JoystickSize - ThumbSize) / 2f;

    private readonly Canvas canvas;
    private readonly RectTransform joystick;
    private readonly RectTransform thumb;
    private readonly Button interact;
    private readonly Sprite circle;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
    private int moveFinger = NoFinger;
    private int lookFinger = NoFinger;
    private bool interactionRequested;

    internal Vector2 Movement { get; private set; }
    internal Vector2 LookDelta { get; private set; }

    internal MobilePlayerControls()
    {
        var root = new GameObject("Mobile Controls", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 101;
        circle = CreateCircleSprite();

        joystick = CreateImage("Movement Joystick", root.transform, Vector2.zero,
            JoystickSize, new Color(0.06f, 0.11f, 0.16f, 0.67f)).rectTransform;
        thumb = CreateImage("Joystick Thumb", joystick, Vector2.one * 0.5f,
            ThumbSize, new Color(0.82f, 0.91f, 1f, 0.95f)).rectTransform;
        thumb.GetComponent<Image>().raycastTarget = false;

        var background = CreateImage("Interact", root.transform, Vector2.right,
            104f, new Color(0.06f, 0.11f, 0.16f, 0.93f));
        interact = background.gameObject.AddComponent<Button>();
        interact.targetGraphic = background;
        interact.onClick.AddListener(() => interactionRequested = true);

        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI))
            .GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(interact.transform, false);
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.offsetMin = Vector2.zero;
        label.rectTransform.offsetMax = Vector2.zero;
        label.text = "Interact";
        label.fontSize = 21f;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;

        interact.gameObject.SetActive(false);
        root.SetActive(false);
    }

    internal void ReadTouches(bool enabled)
    {
        ReadTouchFrame(enabled, enabled ? Input.touchCount : 0, Input.GetTouch);
    }

    private void ReadTouchFrame(bool enabled, int touchCount, System.Func<int, Touch> readTouch)
    {
        canvas.gameObject.SetActive(enabled);
        LookDelta = Vector2.zero;
        if (!enabled)
        {
            moveFinger = lookFinger = NoFinger;
            Movement = Vector2.zero;
            thumb.anchoredPosition = Vector2.zero;
            SetInteractionAvailable(false);
            return;
        }

        float shortSide = Mathf.Min(Screen.width, Screen.height);
        canvas.scaleFactor = shortSide / 600f;
        Rect safeArea = Screen.safeArea;
        joystick.anchoredPosition = safeArea.min / canvas.scaleFactor + new Vector2(90f, 90f);
        interact.image.rectTransform.anchoredPosition =
            new Vector2(safeArea.xMax - Screen.width, safeArea.yMin) / canvas.scaleFactor + new Vector2(-90f, 90f);

        bool foundMove = false;
        bool foundLook = false;
        for (int i = 0; i < touchCount; i++)
        {
            Touch touch = readTouch(i);
            if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                continue;

            if (touch.phase == TouchPhase.Began)
            {
                if (moveFinger == NoFinger &&
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(joystick, touch.position, null, out var startOffset) &&
                    startOffset.sqrMagnitude <= JoystickSize * JoystickSize / 4f)
                    moveFinger = touch.fingerId;
                else if (lookFinger == NoFinger && touch.position.x > Screen.width * 0.5f &&
                    !StartsOverUi(touch))
                    lookFinger = touch.fingerId;
            }

            if (touch.fingerId == moveFinger)
            {
                foundMove = true;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(joystick, touch.position, null, out var offset);
                thumb.anchoredPosition = Vector2.ClampMagnitude(offset, JoystickRadius);
                Movement = thumb.anchoredPosition / JoystickRadius;
            }
            else if (touch.fingerId == lookFinger)
            {
                foundLook = true;
                if (touch.phase == TouchPhase.Moved)
                    LookDelta = touch.deltaPosition / shortSide;
            }
        }

        if (!foundMove)
        {
            moveFinger = NoFinger;
            Movement = Vector2.zero;
            thumb.anchoredPosition = Vector2.zero;
        }
        if (!foundLook)
            lookFinger = NoFinger;
    }

    private bool StartsOverUi(Touch touch)
    {
        var events = EventSystem.current;
        if (events == null) return false;

        events.RaycastAll(new PointerEventData(events) { position = touch.position, pointerId = touch.fingerId }, uiHits);
        foreach (var hit in uiHits)
        {
            // Decorative HUD graphics can be raycast targets too. Only reserve actual UI controls.
            if (hit.module is GraphicRaycaster &&
                (ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject) != null ||
                 ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject) != null ||
                 ExecuteEvents.GetEventHandler<IDragHandler>(hit.gameObject) != null))
                return true;
        }
        return false;
    }

    internal void SetInteractionAvailable(bool available)
    {
        interact.gameObject.SetActive(available);
        if (!available)
            interactionRequested = false;
    }

    internal bool ConsumeInteraction()
    {
        bool requested = interactionRequested;
        interactionRequested = false;
        return requested;
    }

    internal void DestroyCanvas()
    {
        Object.Destroy(canvas.gameObject);
        Object.Destroy(circle.texture);
        Object.Destroy(circle);
    }

    private Image CreateImage(string name, Transform parent, Vector2 anchor, float size, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = anchor;
        image.rectTransform.anchoredPosition = Vector2.zero;
        image.rectTransform.sizeDelta = Vector2.one * size;
        image.sprite = circle;
        image.alphaHitTestMinimumThreshold = 0.5f;
        image.color = color;
        return image;
    }

    private static Sprite CreateCircleSprite()
    {
        const int size = 128;
        const float radius = size / 2f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = new Vector2(x + 0.5f - radius, y + 0.5f - radius).magnitude;
                byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(radius - distance) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect);
    }
}
