using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class MenuManager : MonoBehaviour
{
    public static MenuManager Instance { get; private set; }

    /* INPUT */
    [Header("Input - Left Controller")]
    [Tooltip("Left Y button -> opens/closes Inventory. " +
             "Bind to: XRI LeftHand Interaction / secondaryButton")]
    public InputActionProperty inventoryButtonAction;

    [Tooltip("Left Menu/Start button -> opens/closes Pause. " +
             "Bind to: XRI LeftHand Interaction / menu")]
    public InputActionProperty pauseButtonAction;

    [Tooltip("Enable to use XR direct polling instead of Input Action Asset")]
    public bool useDirectPolling = false;


    [Header("Panels")]
    [Tooltip("Canvas / panel shown when Inventory is open")]
    public GameObject inventoryPanel;

    [Tooltip("Harvest/Tool/Seeds tab buttons -- a sibling of InventoryPanel under MenuCanvas, not a " +
             "child of it, so it needs its own explicit show/hide alongside InventoryPanel rather " +
             "than following it automatically")]
    public GameObject tabBar;

    [Tooltip("Canvas / panel shown when Pause is open")]
    public GameObject pausePanel;

    [Tooltip("Settings panel - opened from inside Pause")]
    public GameObject settingsPanel;

    [Tooltip("Scrollable rack of tool interactables - shown when the Tool tab is selected inside " +
             "the Y-button backpack")]
    public GameObject toolInventoryPanel;

    public enum InventoryTab { Harvest, Tool, Seeds }

    [Header("Inventory Tabs (Y-button backpack)")]
    [Tooltip("The harvest grid (crops, eggs, ...) -- shown only while the Harvest tab is selected")]
    [FormerlySerializedAs("cropsTabContent")]
    public GameObject harvestTabContent;

    [Tooltip("InventoryPanel's own solid background -- covers a large area (the whole backpack " +
             "canvas), so it stays visible only on the Harvest tab. Otherwise it sits between the " +
             "player and whatever's on the Tool/Seeds sub-panel below and visually blocks it, " +
             "even though that sub-panel isn't actually behind it.")]
    public Image inventoryBackgroundImage;

    [FormerlySerializedAs("cropsTabButton")]
    public Button harvestTabButton;
    public Button toolTabButton;
    public Button seedsTabButton;

    [Tooltip("Tint applied to whichever tab button is currently selected, so it's visually obvious " +
             "which one you're on -- the other two stay at their normal Image color")]
    public Color selectedTabColor = new Color(1f, 0.85f, 0.3f, 1f);
    private Color harvestTabDefaultColor, toolTabDefaultColor, seedsTabDefaultColor;
    private bool tabDefaultColorsCaptured;

    /* Current tab, also the tab the backpack reopens to. */
    private InventoryTab currentTab = InventoryTab.Harvest;

    [Tooltip("Locomotion providers (ActionBasedContinuousMoveProvider, turn providers, etc.) " +
             "disabled while the harvest inventory or tool inventory is open -- same reasoning as " +
             "ShopInteractionController: don't let the player wander (or, for the tool rack, " +
             "turn) while browsing a menu.")]
    public Behaviour[] menuLocomotionProvidersToDisable;


    [Header("Menu Placement")]
    public float menuDistance = 1.5f;
    public float menuHeightOffset = 0.1f;

    [Tooltip("How far below the backpack's own panel the Tool rack / Seed picker sub-panel sits " +
             "when its tab is selected. Tool and Seeds share this one slot (never shown at the " +
             "same time), positioned relative to the backpack panel itself rather than " +
             "independently off the camera -- otherwise both land at the exact same spot in front " +
             "of the player and visually overlap it.")]
    public float subPanelVerticalOffset = 0.58f;

    [Tooltip("Extra upward nudge applied only to the Seeds tab's position, on top of " +
             "subPanelVerticalOffset -- compensates for the seed picker canvas being centered on " +
             "the shared anchor point rather than offset by a fixed label height the way the Tool " +
             "rack's cue is, so both tabs' content ends up starting the same distance under the tab bar.")]
    public float seedsTabExtraHeight = 0.1f;

    [Tooltip("Where the tool inventory rack sits while closed. It is never " +
             "SetActive(false) -- disabling its sockets would drop whatever " +
             "tool is currently seated in them -- so it's parked out of reach instead.")]
    public Vector3 toolInventoryHiddenPosition = new Vector3(0f, -500f, 0f);

    [Header("Camera")]
    [Tooltip("Assign CenterEyeAnchor or Main Camera")]
    public Transform vrCamera;


    private bool inventoryOpen = false;
    private bool pauseOpen = false;

    private bool bWasPressed = false;
    private bool menuWasPressed = false;

    /* True while the backpack's Tool tab is open. */
    public bool ToolInventoryOpen => inventoryOpen && currentTab == InventoryTab.Tool;

    /* True while the backpack is open on any tab. */
    public bool InventoryOpen => inventoryOpen;


    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        /* Hide the rack by position, not SetActive. */
        if (toolInventoryPanel != null)
            toolInventoryPanel.SetActive(true);

        if (vrCamera == null && Camera.main != null)
            vrCamera = Camera.main.transform;

        /* HideAll() runs in Start so InventoryManager's Awake isn't skipped. */
    }

    void Start()
    {
        HideAll();

        if (harvestTabButton != null) harvestTabButton.onClick.AddListener(() => SetInventoryTab(InventoryTab.Harvest));
        if (toolTabButton != null) toolTabButton.onClick.AddListener(() => SetInventoryTab(InventoryTab.Tool));
        if (seedsTabButton != null) seedsTabButton.onClick.AddListener(() => SetInventoryTab(InventoryTab.Seeds));
    }

    void OnEnable()
    {
        if (!useDirectPolling)
        {
            EnableAction(inventoryButtonAction, OnInventoryButtonPressed);
            EnableAction(pauseButtonAction, OnPauseButtonPressed);
        }
    }

    void OnDisable()
    {
        if (!useDirectPolling)
        {
            DisableAction(inventoryButtonAction, OnInventoryButtonPressed);
            DisableAction(pauseButtonAction, OnPauseButtonPressed);
        }
    }

    void Update()
    {
        if (!useDirectPolling) return;

        /* Left Y opens the backpack. */
        bool bNow = XRInput.Button(UnityEngine.XR.XRNode.LeftHand,
                              UnityEngine.XR.CommonUsages.secondaryButton);
        if (bNow && !bWasPressed) ToggleInventory();
        bWasPressed = bNow;

        /* Left hand Menu button -> Pause */
        bool menuNow = XRInput.Button(UnityEngine.XR.XRNode.LeftHand,
                                 UnityEngine.XR.CommonUsages.menuButton);
        if (menuNow && !menuWasPressed) TogglePause();
        menuWasPressed = menuNow;
    }

    void OnInventoryButtonPressed(InputAction.CallbackContext ctx) => ToggleInventory();

    void ToggleInventory()
    {
        /* No backpack while shopping or milking. */
        if (!inventoryOpen && (ShopUI.AnyOpen || MilkingStall.AnyBusy)) return;

        bool wasOpen = inventoryOpen;
        CloseAllMenus();

        if (!wasOpen) OpenInventory();
    }

    void OpenInventory()
    {
        inventoryOpen = true;

        /* Place the whole MenuCanvas in front of the player. */
        PositionPanel(inventoryPanel.transform.parent.gameObject);
        SetActive(inventoryPanel, true);
        SetActive(tabBar, true);
        /* reopen to whichever tab was last selected */
        SetInventoryTab(currentTab);
        DisableMenuLocomotion();
        PauseGameClock();
        GameSfx.Play(GameSfx.Kind.MenuOpen);
        Debug.Log("[MenuManager] Inventory opened.");
    }

    void CloseInventory()
    {
        inventoryOpen = false;
        SetActive(inventoryPanel, false);
        SetActive(tabBar, false);

        /* Hide the tab content outside the panel too. */
        if (toolInventoryPanel != null)
            toolInventoryPanel.transform.position = toolInventoryHiddenPosition;
        SeedPickerUI.Instance?.Close();

        RestoreMenuLocomotion();
        ResumeGameClock();
        GameSfx.Play(GameSfx.Kind.MenuClose);
        Debug.Log("[MenuManager] Inventory closed.");
    }

    /* Switches the visible tab inside the backpack. */
    public void SetInventoryTab(InventoryTab tab)
    {
        currentTab = tab;
        UpdateTabHighlight(tab);

        SetActive(harvestTabContent, tab == InventoryTab.Harvest);
        if (inventoryBackgroundImage != null)
            inventoryBackgroundImage.enabled = (tab == InventoryTab.Harvest);

        if (tab == InventoryTab.Tool)
        {
            PositionSubPanel(toolInventoryPanel.transform);

            /* Return loose tools to the rack. */
            ReturnToRackOnDrop.ReturnAllNow();
        }
        else if (toolInventoryPanel != null)
        {
            toolInventoryPanel.transform.position = toolInventoryHiddenPosition;
        }

        if (tab == InventoryTab.Seeds && SeedPickerUI.Instance != null)
        {
            /* Nudge the seed picker up to line up with the rack. */
            Vector3 pos = SubPanelPosition() + Vector3.up * seedsTabExtraHeight;
            SeedPickerUI.Instance.OpenViewOnly(pos, inventoryPanel.transform.rotation);
        }
        else
        {
            SeedPickerUI.Instance?.Close();
        }
    }

    Vector3 SubPanelPosition()
    {
        return inventoryPanel.transform.position - Vector3.up * subPanelVerticalOffset;
    }

    /* Remember the button's original color. */
    void UpdateTabHighlight(InventoryTab tab)
    {
        if (!tabDefaultColorsCaptured)
        {
            if (harvestTabButton != null) harvestTabDefaultColor = harvestTabButton.image.color;
            if (toolTabButton != null) toolTabDefaultColor = toolTabButton.image.color;
            if (seedsTabButton != null) seedsTabDefaultColor = seedsTabButton.image.color;
            tabDefaultColorsCaptured = true;
        }

        if (harvestTabButton != null) harvestTabButton.image.color = tab == InventoryTab.Harvest ? selectedTabColor : harvestTabDefaultColor;
        if (toolTabButton != null) toolTabButton.image.color = tab == InventoryTab.Tool ? selectedTabColor : toolTabDefaultColor;
        if (seedsTabButton != null) seedsTabButton.image.color = tab == InventoryTab.Seeds ? selectedTabColor : seedsTabDefaultColor;
    }

    void PositionSubPanel(Transform panel)
    {
        if (panel == null || inventoryPanel == null) return;
        panel.position = SubPanelPosition();
        panel.rotation = inventoryPanel.transform.rotation;
    }

    void OnPauseButtonPressed(InputAction.CallbackContext ctx) => TogglePause();

    void TogglePause()
    {
        bool wasOpen = pauseOpen;
        CloseAllMenus();

        if (!wasOpen) OpenPause();
    }

    /* Closes every menu. */
    public void CloseAllMenus()
    {
        if (pauseOpen) ClosePause();
        if (inventoryOpen) CloseInventory();
        SeedPickerUI.Instance?.Close();
    }

    /* Freezes or restores movement and time for another menu. */
    static readonly object popupLockOwner = new object();

    public void FreezeForMenu()
    {
        LocomotionLock.Lock(popupLockOwner, menuLocomotionProvidersToDisable);
        PauseGameClock();
    }

    public void UnfreezeForMenu()
    {
        LocomotionLock.Unlock(popupLockOwner);
        ResumeGameClock();
    }

    /* Locks or unlocks movement through LocomotionLock. */
    void DisableMenuLocomotion()
    {
        LocomotionLock.Lock(this, menuLocomotionProvidersToDisable);
    }

    void RestoreMenuLocomotion()
    {
        LocomotionLock.Unlock(this);
    }

    /* Pause day progression without touching timeScale. */
    static void PauseGameClock()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.IsPaused = true;
    }

    static void ResumeGameClock()
    {
        if (GameClock.Instance != null)
            GameClock.Instance.IsPaused = false;
    }

    void OpenPause()
    {
        pauseOpen = true;
        Time.timeScale = 0f;
        PositionPanel(pausePanel);
        SetActive(pausePanel, true);
        SetActive(settingsPanel, false);
        GameSfx.Play(GameSfx.Kind.MenuOpen);
        Debug.Log("[MenuManager] Game paused.");
    }

    void ClosePause()
    {
        pauseOpen = false;
        Time.timeScale = 1f;
        SetActive(pausePanel, false);
        SetActive(settingsPanel, false);
        GameSfx.Play(GameSfx.Kind.MenuClose);
        Debug.Log("[MenuManager] Game resumed.");
    }

    /* Pause panel -> Resume button */
    public void OnResumePressed() => ClosePause();

    /* Pause panel -> Settings button */
    public void OnSettingsPressed()
    {
        SetActive(pausePanel, false);
        PositionPanel(settingsPanel);
        SetActive(settingsPanel, true);
    }

    /* Settings panel -> Back button */
    public void OnSettingsBackPressed()
    {
        SetActive(settingsPanel, false);
        PositionPanel(pausePanel);
        SetActive(pausePanel, true);
    }

    /* Pause panel -> Quit button */
    public void OnQuitPressed()
    {
        /*Time.timeScale = 1f;
        HideAll();
        SceneManager.LoadScene("StartMenu");*/

        Time.timeScale = 1f;
        #if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
        #else
        Application.Quit();
        #endif

    }


    void PositionPanel(GameObject panel)
    {
        if (panel == null) return;

        if (GetMenuPose(out Vector3 position, out Quaternion rotation))
        {
            panel.transform.position = position;
            panel.transform.rotation = rotation;
        }
    }

    /* Where menus appear in front of the player. */
    public bool GetMenuPose(out Vector3 position, out Quaternion rotation)
    {
        if (vrCamera == null)
        {
            position = default;
            rotation = default;
            return false;
        }

        Vector3 forward = vrCamera.forward;
        forward.y = 0f;
        if (forward == Vector3.zero) forward = Vector3.forward;
        forward.Normalize();

        position = vrCamera.position + forward * menuDistance + Vector3.up * menuHeightOffset;
        rotation = Quaternion.LookRotation(forward);
        return true;
    }

    void HideAll()
    {
        SetActive(inventoryPanel, false);
        SetActive(tabBar, false);
        SetActive(pausePanel, false);
        SetActive(settingsPanel, false);

        if (toolInventoryPanel != null)
            toolInventoryPanel.transform.position = toolInventoryHiddenPosition;
    }

    static void SetActive(GameObject go, bool state)
    {
        if (go != null) go.SetActive(state);
    }

    static void EnableAction(InputActionProperty prop, System.Action<InputAction.CallbackContext> cb)
    {
        if (prop.action == null) return;
        prop.action.Enable();
        prop.action.performed += cb;
    }

    static void DisableAction(InputActionProperty prop, System.Action<InputAction.CallbackContext> cb)
    {
        if (prop.action == null) return;
        prop.action.performed -= cb;
        prop.action.Disable();
    }
}