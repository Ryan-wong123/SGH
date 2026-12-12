# SGH Architecture

## Evidence and system boundary

Implementation snapshot: 8 September 2026. Read with [PRD.md](PRD.md), which contains player flow, scene puzzle thresholds, answers, rewards, and acceptance scenarios. This document describes source and serialized configuration; runtime recovery and rendering still require Unity/two-client verification.

Unity editor is `6000.3.11f1`; package manifest pins URP `17.3.0`, Input System `1.19.0`, and Unity Test Framework `1.6.0`. Player scripts currently use legacy `Input` axes/buttons. Enabled build scenes are Lobby and GameScene. SampleScene is disabled; `_Recovery` scenes are not the build flow.

```mermaid
flowchart TD
    L[Lobby: identity, SMTP entry, avatar, rooms] --> P[Photon PUN / Realtime room]
    P --> G[GameScene clients]
    G --> S[PuzzleStateManager and puzzle UI]
    S --> R[Room properties and RPC effects]
    S --> A[Master client's in-memory CSV logger]
    A --> D[Downloads CSV]
    D --> M[Organiser client: Gmail SMTP]
    L --> C[Separate Photon Chat connection]
    G --> C
    H[Optional HTTPS CSV email API] --> B[Server SMTP sender]
```

There is no Unity-to-HTTP-API edge in the current code. Photon Cloud transports gameplay state; a replaceable player client acts as master. The .NET service handles email only, not rooms, chat, timers, puzzle validation, or analytics storage.

## Source map

| Area | Responsibilities |
| --- | --- |
| `Assets/Scripts/networking` | Home form, Photon identity/connect/rejoin, room creation/list/join/start, Chat, in-memory SMTP details. |
| `CharacterSelection.cs`, `GameManager.cs` | Avatar property, Photon spawning, inactive-avatar cleanup, gameplay rejoin, leave/restart/quit. |
| `Assets/Scripts/Player` | Owned movement/camera, crosshair, tags, inventory, clue collection, route pointer and waypoint triggers. |
| `Assets/Scripts/Interactable`, `Keypad` | Puzzle entry, pickups, highlighting, door hinge/unlock, world keypad buttons, synchronized moving object. |
| `Assets/Scripts/Puzzle` | Stage/turn authority, validators, card and control synchronization, optional score summary, CSV logger and unused HTTP settings asset type. |
| `Assets/Scripts/UI` | Shared clue/comic controls, queued notifications, sidebar, inventory rendering, loading UI, date labels. |
| `StorylineDirector.cs`, `TriggerComic.cs`, `QueueNumberDisplay.cs` | Stage-driven scene effects, room-wide comic triggers, queue/status display and flashing. |
| `core/DateFormatAttribute.cs` | Inspector date-format selector and preview, with editor-only drawer guarded by `UNITY_EDITOR`. |
| `Assets/Scenes`, `Assets/Prefabs`, `Assets/Resources` | Scene references, answer configuration, UI events, Photon-instantiated Doctor/Nurse/Therapist prefabs. |
| `backend/SghCsvEmailApi` | Independent ASP.NET Core .NET 10 multipart CSV-to-email service. |

Filename/type mismatches matter when searching: `GameTimeManager.cs` defines `GameTimerManager`; `PuzzlePanelTrigger.cs` defines `PuzzleTrigger`; `SlideShowUI.cs` defines `SlideshowUI`; `SideBarMenuManager.cs` defines `SidebarMenuManager`; `CrossHairInteractor.cs` defines `CrosshairInteractor`; `PhotonSyncedInputField.cs` defines `PhotonSyncedTMPInputField`; `MovementTargetNetworked.cs` defines `MovementTargetForward`.

Photon, TextMesh Pro examples, LeanTween, and Unity packages are vendor dependencies. Rotation puzzle scripts are local auxiliary code, not a twelfth registered puzzle. Tutorial Readme/editor code supports Unity's project introduction.

## Lobby, identity, and avatar lifecycle

`Network.Start` establishes a GUID user ID in PlayerPrefs (`PhotonUserId`), assigns it to Photon authentication, enables automatic scene sync, connects, and ensures a ChatManager exists. It clears the old saved nickname and runtime SMTP details. The home form advances through username, sender email, app password, and recipient; only after completion does it set NickName/PlayerTag and show room-list controls.

`SessionSmtpCredentials` validates addresses using MailAddress, trims input, removes spaces from the app password, and keeps strings in static memory. Only `SessionOrganizerActorNumber` is shared with the room; credentials are not Photon properties. The room creator writes that actor number on joining. It is not automatically replaced when Photon elects another master.

`CreateRoomManager` caches discoverable rooms, checks names, creates a random six-character password from an ambiguity-reduced alphabet, and builds RoomOptions with capacity, PlayerTtl 600000 ms, EmptyRoomTtl 0 ms, and PublishUserId. `RoomPassword` is exposed to the lobby. Failed creates retry after two seconds. This is client-managed room UX, not server access authorization.

`JoinRoomManager` maintains a cached room list and instantiates entries under `contentPanel`; the selected waiting room's password is checked locally. It populates waiting-room players and gates Start to the master. Start publishes `GameStarted` as a lobby-visible room property, keeps IsVisible and IsOpen true, broadcasts loading UI, and calls `PhotonNetwork.LoadLevel("GameScene")`. Running rooms appear with a rejoin label. The Lobby calls `RejoinRoom` for a running room only when its name matches the local cached room; it does not use a fresh `JoinRoom` for that selection. `LoadingScreenManager` displays a random tip and Photon loading progress; its fade loops calculate alpha but do not apply it to a graphic.

Its OnJoinRandomFailed fallback creates an unnamed room with the same rejoin and empty-room lifetimes but no password, then assigns the organiser after joining.

`CharacterSelection.SetCharacter` writes `CharacterIndex` and colors selection buttons. GameScene prefab order is Doctor, Nurse, Therapist. `GameManager` waits 0.5 seconds, checks for an existing owned PlayerController, selects a spawn by sorted ActorNumber, and uses PhotonNetwork.Instantiate. Missing/invalid index becomes 0. Four spawn transforms are assigned; overflow uses spawn 0. No role-specific mechanics or role reservation is implemented.

`PlayerController` creates a PlayerTagDisplay if needed, enables its owned camera, disables the owned PhotonTransformView component, and disables remote camera roots. Movement is camera-relative on the horizontal plane using CharacterController.SimpleMove; mouse pitch clamps to ±85 degrees; walking updates `isWalking`. Only the owned avatar handles Q and writes the gameplay cursor state. Other UI systems also write cursor state, so test cursor behavior with both movement and panels.

`PlayerTagDisplay` derives name from PlayerTag, NickName, then actor fallback, positions text above renderer bounds, faces an active camera, and normally hides the owned player's tag.

## Gameplay state and authority

`PuzzleStateManager` is the integration point for eleven `IPuzzle` handlers and stage panels. `IPuzzle` contains only `bool IsSolved()`; reset is explicitly dispatched by the state manager, not defined by the interface. The singleton is scene-owned and clears Instance when destroyed. It must not persist its scene panel/handler references into Lobby; the next GameScene creates fresh puzzle and score managers. Temporary network disconnects leave the current scene intact.

| State | Writer / transport | Reader and recovery |
| --- | --- | --- |
| `CharacterIndex`, `PlayerTag` player properties | Local player | Spawn choice and tags. |
| `RoomPassword` room property | Creator; exposed to lobby | Join UI compares locally. |
| `SessionOrganizerActorNumber` | Creator | SMTP eligibility; independent of current master. |
| `SGH_DraggableCardSeed` | Lobby master on Start Game, confirmed before loading GameScene | Each `DraggableCardShuffler` derives its tray order from the shared seed on first activation, including after a scene reload on rejoin. Layout groups display cards in shuffled sibling order, and returning cards are reinserted by their original shuffle rank. |
| `PuzzleLocked`, `LockOwner` | Master receives remote requests by RPC | Entry, submit visibility and membership repair. |
| `SGH_Puzzle_Grant` | Master writes an integer array containing stage, trigger view ID, owner and show-clue flag together with the lock | Clients present the attempt on a fresh property update only. A cached grant does not reopen a panel on rejoin or master migration. |
| `Round` room integer | Master | Clients reset their `PlayedRound` boolean when it changes. |
| `PlayedRound` player boolean | Each client | Master checks all active players to advance turn round. It is not an integer round number. |
| `PendingAdvanceStage`, `PendingAdvanceAt` | Successful submitter writes room properties | Master polls due time and executes main-stage completion; initializes/repairs on master switch. |
| `SGH_ClueRewardGranted_{stage}` | Master writes `true` after broadcasting a completed stage's clue reward | Master skips another award when a buffered completion RPC replays or authority changes; the current master also keeps a local guard until the room update arrives. |
| `CurrentStage` | Local field updated by buffered stage/advance RPCs | No dedicated room property storing a complete current-stage snapshot. |
| Timer end time | StartTimer broadcasts buffered SyncTimer(float) | Clients subtract PhotonNetwork.Time; not stored in room properties. |
| `Score_Puzzle{stageInt+1}` | Master, optionally via request RPC | Optional wrong-count summary. Stored label is offset by one from runtime stage. |

Master authority is the coordination design, not a fully enforced server-validation boundary. `Submit()` evaluates locally, scheduling is written by the successful client, and managed-button visibility is not an authorization check on every method. Some all-client completion hooks emit additional shared RPCs themselves. Do not describe all global effects as executed only once by a server.

Clue rewards for stages 2, 4, 5, 7, and 9 are emitted by the master after the shared completion RPC. The clue addition is buffered for rejoining players; the `Password Clue` popup is transient and sent once to current players. The room reward marker prevents normal replay from emitting the popup again, but its write and the two RPCs are not an atomic transaction.

### Attempt and main-stage transition

```mermaid
sequenceDiagram
    participant U as Interacting client
    participant M as Master client
    participant R as Photon room
    participant A as All clients
    U->>M: Request attempt lock if non-master
    M->>R: Set lock, owner and grant if still unlocked
    R->>A: Confirm winning attempt
    U->>R: PlayedRound = true
    A->>A: Open puzzle or show clue then open
    U->>U: Submit evaluates current manager
    U->>M: Analytics event if non-master
    U->>R: Successful main stage: pending stage and due time
    M->>R: Read due time and clear pending fields
    M->>A: Buffered RPC_AdvanceStageForAll
    A->>A: Completion hooks, reward, panel, route
    M->>R: Unlock and possibly advance turn round
```

For online starts, the master validates the requesting player, stage and trigger. Photon checks that `PuzzleLocked` is still false when applying the grant. Only the successful update opens the puzzle and marks the winning player's turn. A client ignores interactions while its panel is open. After closing, a participant with matching stage and owner access can reopen locally without changing the submit owner or reopening teammates' panels.

The master includes the clue decision in the grant. Each receiving trigger tracks `clueAlreadyViewed` locally. The clue callback checks stage and owner before opening. `OpenCurrentStagePanel` records submit owner and re-entry access. Managed Submit buttons are found by name; PictureGridManager handles its own submit object and selection count.

Wrong answers remain in the same stage/part, record analytics, and generally mark optional score counts; they do not release the lock. After success, DelayAndAdvance immediately schedules room properties rather than waiting locally. The master reads them in Update, clears pending fields, then sends AllBuffered completion. This is recoverable scheduling, but clearing then broadcasting is not an atomic transaction or exactly-once terminal latch.

The scene delay is two seconds. Multipart changes for Puzzle 4, Diary, and Death Lapses use unbuffered all-client RPCs. Those pages/local flags are not covered by PendingAdvanceStage/At and can be lost during interruption/rejoin. Insulin uses a separate durable room snapshot described below.

### Stage integrations

| Runtime stage | Handler and folder | Special completion/reset integration |
| --- | --- | --- |
| 1 | SymptomsCardManager, activity 1 | All registered slots checked; completion opens 2; reset Activity1 cards/fronts. |
| 2 | BearCardManager, activity 2 | Threshold validator; Crystal1; reset Activity1_2 cards. |
| 3 | PictureGridManager, activity 3 | Exact selected set; completion opens 4; reset shared buttons. |
| 4 | Activity2PuzzleManager, activity 4 | Step placement then two text answers; reset cards and part-2 text/panel state; Crystal2. |
| 5 | WordSearchManager, activity 9 | Complete target paths with no extras; reset rebuilds grid and clears persisted selection/results. |
| 6 | DiaryPuzzleManager, activity 6 | Three configured answer pages; reset all text and stage 1; Crystal3. |
| 7 | RiskTable, activity 10 | Dropdown index comparison; reset values/feedback; opens 8. |
| 8 | PrescriptionManager, activity 7 | Trimmed string answer; reset input; Crystal4. |
| 9 | CrosswordManager, activity 5 | Fixed solution; reset text/results and rebuild cells; switch hint objects. |
| 10 | InsulinPuzzleManager, activity 8 | GameScene permits entry only through the syringe trigger after the chestbox lid has opened. Dedicated syringe submit then nine step matches; reset cards/dropdown/part visibility. |
| 11 | DeathLapsesManager, activity 11 | Stage1Slot/Stage2Slot linked-answer matching; reset cards/unlock flags/second-stage visibility; Crystal5, world movement, CSV. |

PRD.md records exact current thresholds and answers. `DropSlot.allDropSlots` registers on Start and unregisters on destruction, not disable; several validators iterate this global collection. Some reset searches only find active cards. Therefore activation order, tags, card behavior, and panel lifetime affect validation/reset; do not assume every loop is scoped to the currently visible puzzle.

Reward configuration: stage 2→clue 325, 4→154, 5→477, 7→28, 9→135. Crystal rewards occur after 2, 4, 6, 8, 11. GameScene restricts the phone trigger to stage 1, the syringe trigger to stage 10, and the mortuary chest trigger to stage 11. Stage 10 also checks that its chestbox lid has received an open state; buffered door RPCs replay this history for clients that rejoin. The phone is hidden by a buffered RPC after stage 1; stage 2 still awards Time Crystal1 without hiding it a second time. Trigger hiding honors `dontDestroyOnCompletion` and Photon view references. `puzzle4Object` is unassigned in GameScene. Stage 11 does not increment CurrentStage, stop the timer, or call ShowEndScreen.

## Shared inputs, drag ownership, and event contracts

| Component | Synchronization and persistence |
| --- | --- |
| DraggableCard | IPunObservable streams dragging/name, parent path, anchored position, and scale. Room keys `CardParentPath_`, `CardAnchoredPos_`, `CardScale_`, `CardColor_` append ViewID. Owner persists layout; feedback can be persisted separately. |
| PhotonSyncedTMPInputField | Text to Others by RPC with per-actor sequence rejection; `TMPInputText_<ViewID>` and `TMPInputColor_<ViewID>` restore on enable. Suppression avoids feedback loops. |
| PhotonSyncedTMPDropdown | Value/feedback RPCs to Others; `TMPDropdownValue_` and `TMPDropdownColor_` by ViewID; restores on enable. |
| PhotonSyncedUIButtonColor | Selection/result are distinct; AllViaServer RPCs order toggles and results. `UIButtonSelected_` and `UIButtonResultState_` by ViewID persist state; StateChanged refreshes picture selection/count. PictureGridManager also reconciles its count and Submit visibility with button state each frame while active, so a missed callback does not leave the UI stale. Group metadata does not enforce single selection. |
| CrosswordManager | `P5CW_<x>_<y>` text; `P9CW_RESULT_<x>_<y>` feedback; events for live changes and room-state replay on enable/build. Coordinates in the solution and visual grid differ. |
| WordSearchManager | `P5WS_<x>_<y>` packs result enum and selected bit; reliable events plus property callbacks. Target letters are fixed; filler is generated deterministically from room name (scene name offline) and grid size, giving clients matching boards. |
| PuzzleFeedbackSyncExtensions | Routes feedback through sync components when present, otherwise falls back to local graphic color. |

A non-owner card drag starts an immediate local preview and requests ownership. Owner/master handles transfer. Incoming owner position does not overwrite an active local drag. If released over a slot while transfer is pending, the card stores that target and finalizes after the EventSystem drop pass and transfer. Occupancy is rechecked; failed transfer reverts the preview. Other clients see the dragging actor tag. Ownership controls card layout, independently of the puzzle submission lock. Right-click opens CardPopupManager locally; front/back helpers are not another puzzle stage.

Hierarchy paths are used for parent restoration, including same-name sibling disambiguation. Preserve path roots, relevant names, PhotonView IDs, tags, and prefab references when editing assets. Crossword/word-search cell managers are responsible for dynamically generated grid state; do not assume a generated cell PhotonView alone supplies stable synchronization.

### Application event allocation

| Code | Current producers | Current payload shape |
| --- | --- | --- |
| 61 | GameSessionCsvLogger | 8 fields: event kind, room, actor, name, puzzle, result, elapsed, snapshot. |
| 62 | ClueUI | close-key string, round, remaining. |
| 63 | CrosswordManager text | x, y, text, actor, sequence. |
| 64 | CrosswordManager result | x, y, result enum. |
| 65 | WordSearchManager | x, y, encoded state. |

`SghPhotonEvents` owns this allocation and the `sgh2` protocol version. Codes 41-43
are retired. All senders and receivers migrated together; Network appends `-sgh2`
to the serialized game version to partition old clients/rooms. Each receiver checks
exact array length and field types/ranges before applying data. Analytics and text
also reject a claimed actor that differs from a positive transport sender.

Insulin room keys are `SGH_Insulin_Revision` (nonnegative int),
`SGH_Insulin_Part` (1/2), and `SGH_Insulin_AdvanceAt` (finite nonnegative double;
zero means no deadline). PuzzleStateManager initializes and writes the snapshot;
all clients read it to restore part visibility. A correct selection schedules
PhotonNetwork.Time + 2 using compare-and-swap against the current
revision/part/empty deadline. The master accepts it from the lock owner, or from any
active player while the lock is free, in which case it takes the lock for the sender
in the same conditional write (the lock request and the syringe request are separate
messages and may arrive in either order). A lock held by another player is never
taken over. A non-master client resends the request every two seconds, up to eight
times, until the room snapshot shows a deadline; repeats cannot extend it. Every
rejected request logs its reason with an `[Insulin]` warning. Only the master commits due part 2, also
conditionally against that snapshot. Reset increments the revision, clears the
deadline, sets part 1 and writes the synced dropdown reset in one property update.
A local minimum revision rejects old requests immediately while reset is in flight.
Master migration resumes the room deadline; leaving/disconnecting clears local
caches. No local coroutine decides a room transition. Offline preview retains a
cancelled, revision-checked realtime coroutine. Real server ordering and migration
require two-client verification; offline fixtures do not prove these guarantees.

## Timer and recovery

`GameTimerManager` is in GameTimeManager.cs on GameManager. GameScene overrides the code's 60-second default with 900 seconds. Master-started SyncTimer carries an absolute float Photon timestamp via AllBuffered. Every client computes remaining time in Update; only the master emits threshold warnings. Scene thresholds are 300 and 120 seconds, each with a ten-second slide animation. ResetTimer also broadcasts HideTimeWarning.

Every client calls OnTimerExpired when its copy reaches zero. The state manager performs stage-specific local reset work; the master restarts the shared timer. Stage 0 does nothing. Completion 1→2 and 3→4 does not reset; other numbered completion hooks do, including 11. Clues set Time.timeScale to zero locally, but Photon-time countdown continues. Scaled coroutines/animations can consequently behave differently from the timer and unscaled popup/comic playback.

`Network` caches `PhotonRejoinRoom` in PlayerPrefs whenever the client is in a room, including when it is the last active player, and clears it on explicit leave or in-game quit. A transport disconnect can also invoke OnLeftRoom, so that callback alone does not signal an intentional exit. The Lobby hides Home on join and skips the waiting room when GameStarted is true. PUN synchronizes the scene for non-masters. A returning master loads GameScene directly. Only the standalone Network component in Lobby starts a reconnect/rejoin; the derived room-list and room-creation components also receive Photon callbacks but do not start competing attempts. GameManager first tries ReconnectAndRejoin, then reconnect and cached-room rejoin. If Photon still sees the old actor as active, the client keeps the cached room name for a later retry from Lobby; other rejoin failures clear it. A visible running-room entry does not prove the previous actor can be restored.

On inactive departure the master destroys that player's Photon objects. Rejoin checks for an owned model and respawns if absent, using normal spawn selection rather than saved world coordinates. On lock-owner departure, PuzzleStateManager releases the lock and closes the abandoned puzzle panel on remaining clients so a teammate can explicitly start the attempt; it does not assign ownership to a player who never opened it. An unrelated departure does not end an active owner's attempt. On master switch the manager also initializes missing properties and processes a pending main-stage advance. The blocked-attempt warning uses unscaled time so a locally paused clue cannot leave it on screen.

Recovery limitations:

- Room TTL is not permanent persistence; local caching can be cleared when only one active player remains.
- Buffered stage/door/reward effects and room control state recover parts of the game, not every local UI flag or callback.
- Multipart progression and puzzle trigger first-view flags have no complete durable snapshot.
- Analytics dictionaries live on the master; no replay or transfer reconstructs historic rows on a new master.
- SMTP credentials and organiser identity do not follow master ownership.
- Replaying buffered completion effects can re-emit rewards/movement/timer side effects; replay and duplicate completion require testing.

## World interaction and navigation

CrosshairInteractor raycasts all hits within the configured range (code default three metres), sorts them, and can prioritize keypad buttons. E calls `IInteractable.Interact`; prompts use `GetInteractionPrompt`. HighlightEffect applies emission and optional scale animation with child filters and disable cleanup.

PickupItem broadcasts buffered item/clue addition, sends transient pickup notifications, optionally opens a shared display ID, and requests master destruction. InventorySystem is a local HashSet mirrored by shared calls; InventoryUIManager rebuilds name entries. ClueSystem similarly stores collected IDs, renders locked/revealed icons from its scene catalog, and opens detail images. New collection increments ClueUI unread count.

DoorInteractable checks hard lock and optional inventory key, then buffers open/closed state. It can use an assigned hinge or infer/create one, accounts for leaf direction/mirrored transforms, and rotates instantly or smoothly. Keypad inputs remain local; CheckCombo compares locally and requests master result broadcast. The master relays the result rather than independently evaluating the digits. Granted latches locally, invokes assigned door unlocks, and can add an inventory key; denied resets after a delay. This is game interaction logic, not a security boundary.

MovementTargetForward is a one-shot forward mover, not an IInteractable implementation despite its Interact method. It requests ownership, broadcasts from/to/duration/network timestamp, and interpolates locally. Observable state also transmits movement/reached flags and position. The final puzzle invokes it directly; late-join mid-motion recovery is not a complete timestamp replay.

ObjectivePointer maps shared stage to named paths but follows each route locally. It positions the arrow in front of the camera, projects heading/destination onto the horizontal plane, advances within a 1.5-metre 3D arrival radius, and accepts only the current path/index from WaypointTrigger. Scene offsets are forward 1.5, height -0.5. Serialized route IDs/counts are in PRD.md; no NavMesh route calculation is used.

## Story, comics, clue gates, and popups

StorylineDirector polls on unscaled time every 0.1 seconds. With scene masterControls enabled, the master broadcasts stage effects (buffered in this scene). Effects identify objects by hierarchy path, toggle objects, selectively disable components, update queue/status texts, play audio, queue enter/exit messages, and invoke local UnityEvents. It preserves renderers while disabling many other component types and honors keep-enabled exceptions. Initial audio/popups can be suppressed; historical buffered effects still need replay testing.

Scene directives open Comic 1 at stage 0, update timeline text at stages 3/5, flash Physician Room and Pharmacy boards, enable prescription/intervention pickups as progression permits, open the nurse dialogue at 9, and enable the last-stage comic trigger at 11. Some exit notifications say to continue beyond the door after 3 seconds; stage 8 uses 38 seconds. DynamicDateText, Diary, and Prescription use local DateTime; StorylineDirector can format dates on the broadcasting master. QueueNumberDisplay animates alpha/emission on unscaled time and optionally synchronizes text/flash through Photon.

The owning avatar client requests a comic when it enters an unlocked `TriggerComic`. The master checks the configured trigger and current puzzle stage, then records `StoryComic_Requested_<stage>` in the room. Clients use that property and the existing slideshow close round to present the comic when the shared Clue root is free. Rejoining clients can open an unfinished comic using the existing round. The slideshow’s `_Done` property prevents a completed comic from reopening in the same room.

`ClueUI.ShowById` hides active slideshows before taking the shared button, enables the panel, establishes gate keys, unlocks the cursor, sets local timescale to zero, and clears unread count. In GameScene, regular clues, collected image detail, and SlideshowUI share Close (fileID 1956943073) beneath Clue. Scene clue IDs can map to puzzle panels as well as document panels; inspect mappings before changing them.

| Gate | Stored state | Closing behavior |
| --- | --- | --- |
| Regular clue | Room keys `ClueClose_<sanitized base+id>_Round`, `_Done`, `_Remaining`, and actor-suffixed vote keys storing round numbers | Master begins a round; clients write their votes/count, event 62 refreshes waiting UI; active-player votes determine completion. |
| Comic | Room `ComicClose_<id-or-path>_Round` and `_Done`; player property `ComicClose_<id-or-path>` holds voted round | Local last-slide Close votes; active participants determine completion. Page index itself is local. |
| Collected image | Local detail state | No new shared vote round. |

Vote completion can be marked by observing clients, not exclusively by a master RPC. Both gates exclude inactive players. Votes retain a visible disabled waiting button, and membership/property callbacks recompute counts. SlideshowUI's active instance suppresses legacy close handlers. Disable detaches its listener and stops audio/autoplay; regular clues restore the standard Close visibility path. Do not add competing handlers to this button.

Comic 1: 9 slides, all-player gate, sets main stage 1 on close. Comic 2/3/4/5/6: 6/1/7/2/1 manual slides with gates. Nurse dialogue: 7 timed autoplay slides with audio. End Game Comic: 2 manual slides, no gate, local LeaveRoomAndLoadScene(Lobby). Thus puzzle-chain completion and ending-comic exit are separate actions.

CluePopupUI queues messages FIFO, with fade/slide/hold driven by unscaled time and optional WaitForSecondsRealtime delays. It is not itself networked; callers choose local, other-client, or stage-broadcast presentation. SidebarMenuManager controls one active popup and blocker. CardPopupManager is local image enlargement. Turn-denial warnings and LeanTween timer banners are separate UI paths.

## Analytics schema, lifecycle, and email

GameSessionCsvLogger auto-creates after scene load and persists across scenes. It captures a local sessionPlayedAt timestamp in Awake. Event types are Enter=0, Answer=1, TimeSpent=2, PlayerInput=3. Non-masters send reliable event 61 to MasterClient; the master applies locally. No database, disk journal, server ingestion, or historic-event replay exists.

Rows are keyed by room, actor, puzzle number, and part, in separate individual/team dictionaries. Part markers use `__PUZZLE_PART=<n>__|` for stages 4, 6, 10, 11. Untagged events for those multipart puzzles are dropped by ApplyEvent; crossword forces part 0. Stages 0/2 are excluded. Team submissions retain submitter identity, so they are not aggregated into a single actor-free row.

Snapshots come from slots/cards, selected buttons, input fields, dropdowns, or specialized crossword/word-search serializers. Wrong snapshots often filter already-correct choices. Expected answers in CSV are set from the first successful snapshot, not prepopulated from a universal answer database. Individual wrong attempts use submission snapshots; `LatestInputsByControl` is stored but its combined-input helper is not used by export.

Export sections:

| Section | Columns |
| --- | --- |
| INDIVIDUAL_PLAYER_INPUTS | date_time_played, room_name, player_name, puzzle_number, puzzle_name, total_tries, number_of_times_answer_is_correct, number_of_times_answer_is_wrong, variable wrong_answer_N columns. |
| TEAM_SUBMISSIONS | Same identifiers with submitted_by; tries/correct/wrong and variable wrong_answer_N; expected_correct_answers, time_taken, total_time_taken_across_all_puzzles. |

Individual rows are omitted for 4/part2, 5, 6/parts1–3, 8, 9. Other individual counts belong to the submitter; participant rows may have zero counts. Time uses locally captured attempt intervals; multipart timers keep running across answers. Team total sums team-row times and appears only on the first row. TimeSpent/reset events are not equivalent to a full wall-clock team duration, and untagged multipart timing is discarded. Durations are formatted as spreadsheet text minutes:seconds. CSV escapes quotes, commas, and newlines; it is not a complete spreadsheet-formula sanitization layer.

WriteCsvIfNeeded flushes local timers, requires nonempty individual stats, and refuses non-master export while still in a room. It sets hasWrittenCsv only after successful file I/O and writes UTF-8 to `<UserProfile>/Downloads/gameplay_<sanitized-room>_<timestamp>_<session-id>.csv`, then starts asynchronous SMTP. A normal OnJoinedRoom clears both row dictionaries and attempt timers and refreshes the session date/export ID/write latch. Player.HasRejoined preserves them when the same actor resumes its room. The export ID prevents rapid same-name sessions overwriting files. A failed write remains retryable.

Call sites: Puzzle 11 completion, GameManager.LeaveRoomAndLoadScene, GameManager.QuitGame, and logger.OnLeftRoom. After leaving, the master guard no longer applies, although most non-masters have no aggregated rows and organiser SMTP eligibility fails outside a room. `RestartLevel` takes a separate room-leave path; the standalone QuitButton quits without explicitly requesting export. There is no universal OS-close flush guarantee.

### Active route: Unity direct SMTP

1. Writer must still be in the room and match SessionOrganizerActorNumber to send.
2. Runtime sender/password/recipient must be present on that device.
3. Attach the generated file as text/csv; subject identifies the room and body includes playedAt.
4. Use System.Net.Mail.SmtpClient with smtp.gmail.com port 587, EnableSsl, network delivery, and explicit credentials.
5. Await SendMailAsync in an async-void method; log success or failure.

There is no persistent send queue, retry/backoff, idempotency record, or awaited shutdown. Leaving/quitting can interrupt delivery. Migration can leave the current writer different from the organiser, and historic stats do not transfer. The success log includes the recipient address; documentation must never copy actual recipient values.

### Optional route: ASP.NET Core CSV email service

`backend/SghCsvEmailApi` targets net10.0, with nullable/implicit usings enabled and no separate application package dependencies. Program registers ProblemDetails, exception handling, HTTPS redirection, validated GmailOptions, singleton CsvEmailSender, and rate limiting.

| Endpoint | Implemented contract |
| --- | --- |
| GET /health | 200 with `{ status: "ok" }`; does not test SMTP connectivity. |
| POST /api/gameplay-csv | Form upload with file `csv`, plus `roomName` and `playedAt`; rejects missing/empty file, file above 5 MiB, or filename not ending .csv (case-insensitive). Awaits SMTP, then 204. Invalid form/file checks return 400. |
| Endpoint limiter | Named fixed-window policy: 20 permits per minute, no queue, 429 rejection. No per-user/IP partition is defined. |

The code checks HasFormContentType, then ReadFormAsync; the intended successful upload is multipart. The 5 MiB check occurs after form parsing and is not a custom total-request-body limit. CSV content/schema and playedAt format are not validated. No endpoint authentication/authorization, database, job queue, or recipient parameter is implemented. Room/date strings decorate the email only. SMTP failures use the exception handler rather than recording a retry job.

GmailOptions validates SmtpHost, SmtpPort, SenderEmail, AppPassword and RecipientEmail at startup. Delivery credentials and the fixed recipient must come from deployment configuration/user secrets; no source credential constants remain. CsvEmailSender implements ICsvEmailSender, sanitizes the attachment base filename and propagates request cancellation into SMTP. EnableSsl defaults true; disabling it is accepted only for a loopback SMTP host, supporting the isolated fake SMTP integration tests. Backend success logs omit the recipient. HTTP contracts and real loopback SMTP success, rejection and cancellation are tested separately. The Unity direct SMTP route remains independent.

`SmtpEmailSettings` validates an HTTP endpoint URL, timeout, and enable flag. HTTPS is required except Editor loopback HTTP. It is currently unused by GameSessionCsvLogger; no UnityWebRequest/HttpClient upload caller exists in project scripts. Its enable flag does not disable direct SMTP. The backend uses HTTPS redirection, but the supplied development launch profile listens on localhost HTTP port 5177; deployed TLS configuration must be supplied externally.

## Change and verification boundaries

Changing a puzzle requires its manager, relevant slots/control sync, PuzzleStateManager registration/reset/snapshot/reward, scene bindings, story configuration, and route to remain consistent. Do not silently reinterpret activity numbering or remove serialized references.

Priority follow-ups from this source review: separate conflicting event allocations; persist multipart/terminal state; verify owner/disconnect/reset behavior; prevent repeated completion side effects; define analytics/session reset and migration behavior; consolidate email transport and remove source secrets; validate lobby entry layout. These are findings, not fixes delivered here.

Run the Unity C# compile and git diff checks described in AGENTS.md. Backend code changes additionally require its .NET build. Use synthetic data and explicit test recipients for delivery tests. Two-client Play Mode/build verification must cover all puzzles, timer expiry, rejoin/master switch, clue gates, keypad state, routes, final comic, and repeat sessions. Documentation-only inspection does not establish those runtime outcomes.

Documentation-update verification on 8 September 2026: `dotnet build Assembly-CSharp.csproj --no-restore` passed with 35 warnings and 0 errors. Warnings include obsolete Unity lookup APIs, hidden Photon lifecycle callbacks, and unused/unassigned fields. No gameplay source was changed; generated tracked obj artifacts were restored. Unity Play Mode, two-client recovery, and live SMTP/API delivery were not exercised.


### Automated integration coverage, 2 November 2026

`Tests/AutomatedCoverage.md` records the executed offline/system/backend suites and the separately configured live Photon fixtures. Scene journey tests run the authored Lobby/GameScene and all puzzle validators, rather than substituting always-solved managers. The standalone smoke uses the same journey. Their component/event inputs do not certify two rendered clients or OS/device input.

Generated controls with unassigned PhotonView IDs now retain local visuals/input and skip per-view RPC/property persistence until a valid ID exists; manager-level crossword/word-search synchronization remains authoritative for generated grids. Delayed Activity2/insulin card feedback filters the shared DropSlot registry by subtype. Highlight scaling snaps back during inactive hierarchy shutdown. GameScene's final reward reference now targets the networked stage-11 mortuary trigger (scene ViewID 45), replacing the unrelated syringe mesh; no existing Photon IDs were renumbered. These changes have focused regressions and a passing full-scene journey. Second-room reset now has passing analytics and full repeat-journey regressions. Historic master-local analytics migration and guaranteed quit-time email remain unsupported.


The 2 November follow-up makes every extended suite a PR job without an opt-in flag. `RenderedClientHarness` and the X11 runner add two independent rendered processes, alternating puzzle turns, card ownership acquisition, scene Chat UI and native desktop input probes. Windows build verification and dedicated Linux cloud execution are recorded separately in the coverage manifest. GameScene's inspected 1920x1080 UI CanvasScaler now uses Expand, preserving the reference layout within the screen at ultrawide/portrait ratios. Viewport snapshots cover every puzzle part.


### CI log follow-up, 2 November 2026

Photon's Singapore region code is `asia`, not `sg`. Live and rendered test configuration defaults to `asia` and migrates legacy `sg` inputs without changing dedicated App IDs. Visual CI retains the 256-pixel asset-import cap while rendering all configured viewport sizes; the uncapped job was killed with exit 137 on the hosted runner.

ChatManager now creates a dedicated persistent Chat-only host when first encountered on a GameObject shared with other behaviours. The authored component becomes a scene proxy and supplies its UI references; gameplay managers are no longer carried into another scene by Chat's DontDestroyOnLoad call. Offline CLI system tests fence Chat/network services before cold-start scene Start callbacks and explicitly disable the persistent Chat singleton. GameManager cancels pending spawn on disable and checks the spawn transform before dereferencing it. The scene-load assertion allows 120 seconds for cold CI loads; ordinary puzzle-transition assertions retain their existing deadlines.
