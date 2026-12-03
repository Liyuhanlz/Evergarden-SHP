using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using TMPro;

/* On the Magnifying Glass: shows an info window about whatever is near its
   lens, using an OverlapSphere so it never blocks the hand's ray. */
[RequireComponent(typeof(MagnifyingGlassTool))]
public class MagnifyingGlassTarget : MonoBehaviour
{
    [Tooltip("Where proximity is checked from -- defaults to this object's own transform if left empty")]
    public Transform lensPoint;

    [Tooltip("How close something needs to be to the lens to be identified")]
    public float detectionRadius = 0.08f;

    [Tooltip("Which layers to check -- leave as Everything unless it starts picking up things it shouldn't")]
    public LayerMask detectionMask = ~0;

    [Tooltip("While held, also identifies whatever the hand points at up to this many meters away -- " +
             "so small sprouts can be read without bending down to touch them with the lens. 0 = lens only")]
    public float rayRange = 6f;

    private static readonly RaycastHit[] RayBuffer = new RaycastHit[16];

    [Tooltip("Shared info window")]
    public Canvas infoCanvas;

    public TextMeshProUGUI titleText;
    public TextMeshProUGUI bodyText;

    [Header("Tabs")]
    [Tooltip("Row of tab names under the title -- the current tab is highlighted. Not read aloud.")]
    public TextMeshProUGUI tabBarText;

    [Tooltip("\"B  Next\" hint button in the footer -- pressing B or clicking it shows the next tab")]
    public UnityEngine.UI.Button nextPageButton;

    public Color activeTabColor = new Color(0.30f, 0.50f, 0.20f);
    public Color inactiveTabColor = new Color(0.62f, 0.55f, 0.45f);

    [Tooltip("Drag CenterEyeAnchor or Main Camera here -- only used to face the window toward the player. Defaults to Camera.main if left empty")]
    public Transform playerCamera;

    [Header("Placement (beside the detected object)")]
    [Tooltip("Gap in meters between the object's edge (as seen from the player) and the near edge of the info window")]
    public float sideGap = 0.06f;

    [Tooltip("How far in meters the window is pulled from the object toward the player, so it reads as floating in front rather than level with it")]
    public float towardPlayer = 0.1f;

    [Tooltip("The window's bottom edge never goes lower than this many meters above the ground beneath it -- " +
             "low targets like crops (whose tiles sit partly below ground) would otherwise put half the window underground")]
    public float minHeightAboveGround = 0.5f;

    [Tooltip("How long the info panel stays up after losing proximity before actually hiding -- long enough to read it or press Listen after the animal wanders off, and also bridges brief separations without flicker. If a read-aloud is still playing when this runs out, it stays up until that finishes")]
    public float loseContactGrace = 5f;

    [Tooltip("Once something has been identified, its window stays up (no countdown) for as long as the " +
             "player's head is within this many meters of it -- the lens only has to touch it once. The " +
             "Lose Contact Grace countdown only starts when the player walks away, or a moving target " +
             "(an animal) wanders off")]
    public float keepVisibleDistance = 2f;

    private static readonly Collider[] OverlapBuffer = new Collider[8];
    private static readonly List<Collider> BoundsColliders = new List<Collider>();
    private static readonly List<Renderer> BoundsRenderers = new List<Renderer>();

    /* The nearest thing the lens is near. */
    private Informational currentInfo;
    private Farmland currentFarmland;
    private int pageIndex = 0;
    private Coroutine pendingHide;

    private ButtonEdge readButton, nextButton;

    /* The window's Listen button, also triggered by A. */
    private ReadAloudButton readAloudButton;

    void Awake()
    {
        if (lensPoint == null) lensPoint = transform;
        if (playerCamera == null && Camera.main != null)
            playerCamera = Camera.main.transform;

        if (infoCanvas != null)
            readAloudButton = infoCanvas.GetComponentInChildren<ReadAloudButton>(true);

        TextToSpeech.Prewarm();
    }

    void Update()
    {
        CheckProximity();

        if (!HasSomethingToShow())
        {
            if (pendingHide == null) HideInfo();
            return;
        }

        /* Hide right away when the tool is put down. */
        if (!MagnifyingGlassTool.IsEquipped)
        {
            HideInfo();
            return;
        }

        if (infoCanvas != null && !infoCanvas.gameObject.activeSelf)
            ShowInfo();

        RefreshText();

        /* Keep the window still once the lens loses contact. */
        if (pendingHide == null) PositionCanvas();

        HandleButtonInput();
    }

    void CheckProximity()
    {
        int count = Physics.OverlapSphereNonAlloc(lensPoint.position, detectionRadius, OverlapBuffer, detectionMask, QueryTriggerInteraction.Collide);

        Informational nearestInfo = null;
        Farmland nearestFarmland = null;
        float nearestDist = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider col = OverlapBuffer[i];
            if (col == null) continue;

            /* Skip the glass's own colliders. */
            if (col.transform.IsChildOf(transform)) continue;

            Informational info = col.GetComponentInParent<Informational>();
            Farmland farmland = col.GetComponentInParent<Farmland>();
            if (info == null && farmland == null) continue;

            float dist = (col.transform.position - lensPoint.position).sqrMagnitude;
            if (dist < nearestDist)
            {
                nearestDist = dist;
                nearestInfo = info;
                nearestFarmland = farmland;
            }
        }

        /* Nothing at the lens: look along the hand's pointing ray instead. */
        if (nearestInfo == null && nearestFarmland == null)
            PointedAt(out nearestInfo, out nearestFarmland);

        bool foundSomething = nearestInfo != null || nearestFarmland != null;
        bool sameAsBefore = foundSomething &&
            ((nearestInfo != null && nearestInfo == currentInfo) || (nearestFarmland != null && nearestFarmland == currentFarmland));

        if (foundSomething)
        {
            if (pendingHide != null)
            {
                StopCoroutine(pendingHide);
                pendingHide = null;
            }

            if (!sameAsBefore) pageIndex = 0;

            currentInfo = nearestInfo;
            currentFarmland = nearestFarmland;
        }
        else if (HasSomethingToShow())
        {
            if (PlayerStillNearTarget())
            {
                /* Player is still close, so keep showing. */
                if (pendingHide != null)
                {
                    StopCoroutine(pendingHide);
                    pendingHide = null;
                }
            }
            else if (pendingHide == null)
            {
                /* Out of range: start the grace-period countdown. */
                pendingHide = StartCoroutine(DelayedClear());
            }
        }
    }

    /* The nearest thing with info along the holding hand's ray. */
    void PointedAt(out Informational info, out Farmland farmland)
    {
        info = null;
        farmland = null;
        Transform aim = MagnifyingGlassTool.AimFrom;
        if (!MagnifyingGlassTool.IsEquipped || aim == null || rayRange <= 0f) return;

        int count = Physics.RaycastNonAlloc(new Ray(aim.position, aim.forward), RayBuffer, rayRange,
                                            detectionMask, QueryTriggerInteraction.Collide);
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider col = RayBuffer[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (RayBuffer[i].distance >= nearest) continue;

            Informational hitInfo = col.GetComponentInParent<Informational>();
            Farmland hitFarmland = col.GetComponentInParent<Farmland>();
            if (hitInfo == null && hitFarmland == null) continue;

            nearest = RayBuffer[i].distance;
            info = hitInfo;
            farmland = hitFarmland;
        }
    }

    bool PlayerStillNearTarget()
    {
        Transform target = CurrentTargetTransform();
        if (target == null || playerCamera == null) return false;

        Bounds bounds = TargetBounds(target);
        Vector3 head = playerCamera.position;
        return (bounds.ClosestPoint(head) - head).sqrMagnitude <= keepVisibleDistance * keepVisibleDistance;
    }

    IEnumerator DelayedClear()
    {
        yield return new WaitForSeconds(loseContactGrace);

        /* Don't close while reading aloud. */
        while (readAloudButton != null && readAloudButton.IsReading)
            yield return null;

        pendingHide = null;
        HideInfo();
        currentInfo = null;
        currentFarmland = null;
    }

    void OnDisable()
    {
        if (pendingHide != null)
        {
            StopCoroutine(pendingHide);
            pendingHide = null;
        }

        HideInfo();
        currentInfo = null;
        currentFarmland = null;
    }

    bool HasSomethingToShow()
    {
        if (currentInfo != null && currentInfo.infoData != null) return true;
        if (currentFarmland != null && currentFarmland.cropData != null) return true;
        return false;
    }

    string CurrentDisplayName()
    {
        if (currentInfo != null && currentInfo.infoData != null) return currentInfo.infoData.displayName;
        if (currentFarmland != null && currentFarmland.cropData != null) return currentFarmland.cropData.cropName;
        return "";
    }

    /* One page of the window: its tab and text. */
    struct Page
    {
        public string tab;
        public string text;
        public Page(string tab, string text) { this.tab = tab; this.text = text; }
    }

    /* Reused every frame so building the pages doesn't allocate */
    private static readonly List<Page> Pages = new List<Page>();
    private static readonly List<string> TabNames = new List<string>();

    const string AboutTab = "About";
    const string FactsTab = "Facts";

    /* Builds the list of pages B steps through. */
    List<Page> CurrentPages()
    {
        Pages.Clear();

        if (currentInfo != null && currentInfo.infoData != null)
        {
            Pages.Add(new Page(AboutTab, currentInfo.infoData.summary));
            AddFacts(currentInfo.infoData.facts);
        }
        else if (currentFarmland != null && currentFarmland.cropData != null)
        {
            CropData crop = currentFarmland.cropData;
            Pages.Add(new Page(AboutTab, crop.summary));

            string status = currentFarmland.GrowthStatusText();
            if (status.Length > 0) Pages.Add(new Page("Growth", status));

            string realFarm = crop.RealFarmPage();
            if (realFarm.Length > 0) Pages.Add(new Page("Farm", realFarm));

            string game = crop.GamePage();
            if (game.Length > 0) Pages.Add(new Page("Game", game));

            AddFacts(crop.facts);
        }

        return Pages;
    }

    static void AddFacts(List<string> facts)
    {
        if (facts == null) return;
        foreach (string fact in facts) Pages.Add(new Page(FactsTab, fact));
    }

    Transform CurrentTargetTransform()
    {
        if (currentInfo != null) return currentInfo.transform;
        if (currentFarmland != null) return currentFarmland.transform;
        return null;
    }

    void ShowInfo()
    {
        if (infoCanvas != null) infoCanvas.gameObject.SetActive(true);
        RefreshText();
        PositionCanvas();
    }

    void HideInfo()
    {
        if (infoCanvas != null) infoCanvas.gameObject.SetActive(false);
    }

    void RefreshText()
    {
        if (!HasSomethingToShow()) return;

        List<Page> pages = CurrentPages();
        if (pages.Count == 0) return;
        pageIndex = Mathf.Clamp(pageIndex, 0, pages.Count - 1);

        if (titleText != null)
            titleText.text = CurrentDisplayName();

        if (bodyText != null)
            bodyText.text = pages[pageIndex].text;

        RefreshTabBar(pages);

        /* Nothing to page through -> no point hinting at B */
        if (nextPageButton != null)
            nextPageButton.gameObject.SetActive(pages.Count > 1);
    }

    string CurrentBodyLine()
    {
        List<Page> pages = CurrentPages();
        if (pages.Count == 0) return "";
        return pages[Mathf.Clamp(pageIndex, 0, pages.Count - 1)].text;
    }

    /* Tab bar with the current tab highlighted. */
    void RefreshTabBar(List<Page> pages)
    {
        if (tabBarText == null) return;

        TabNames.Clear();
        foreach (Page page in pages)
            if (!TabNames.Contains(page.tab)) TabNames.Add(page.tab);

        string current = pages[pageIndex].tab;
        string active = ColorUtility.ToHtmlStringRGB(activeTabColor);
        string inactive = ColorUtility.ToHtmlStringRGB(inactiveTabColor);

        var bar = new System.Text.StringBuilder();
        foreach (string tab in TabNames)
        {
            if (bar.Length > 0) bar.Append("  ");

            string label = tab;
            if (tab == current && tab == FactsTab)
                label += " " + FactNumber(pages) + "/" + FactCount(pages);

            if (tab == current) bar.Append("<b><u><color=#").Append(active).Append(">").Append(label).Append("</color></u></b>");
            else bar.Append("<color=#").Append(inactive).Append(">").Append(label).Append("</color>");
        }

        tabBarText.text = bar.ToString();
    }

    int FactCount(List<Page> pages)
    {
        int n = 0;
        foreach (Page page in pages) if (page.tab == FactsTab) n++;
        return n;
    }

    int FactNumber(List<Page> pages)
    {
        int n = 0;
        for (int i = 0; i <= pageIndex; i++) if (pages[i].tab == FactsTab) n++;
        return n;
    }

    /* A reads aloud, B goes to the next page. */
    void HandleButtonInput()
    {
        if (readButton.Pressed(XRNode.RightHand, CommonUsages.primaryButton)) ReadAloud();
        if (nextButton.Pressed(XRNode.RightHand, CommonUsages.secondaryButton)) NextPage();
    }

    void ReadAloud()
    {
        if (readAloudButton != null) readAloudButton.Toggle();
        else TextToSpeech.Speak(CurrentDisplayName() + "\n" + CurrentBodyLine());
    }

    /* Also wired to the "B  Next" footer button, so a ray click works too */
    public void NextPage()
    {
        List<Page> pages = CurrentPages();
        if (pages.Count <= 1) return;

        pageIndex = (pageIndex + 1) % pages.Count;
        RefreshText();
    }

    void PositionCanvas()
    {
        if (infoCanvas == null) return;

        Transform target = CurrentTargetTransform();
        if (target == null || playerCamera == null) return;

        /* Place the window to the player's left of the object. */
        Bounds bounds = TargetBounds(target);

        Vector3 forward = bounds.center - playerCamera.position;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = playerCamera.forward;
        forward.y = 0f;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        /* Half-width of the bounds along the player's right-hand direction. */
        float halfWidth = Mathf.Abs(bounds.extents.x * right.x) + Mathf.Abs(bounds.extents.z * right.z);

        /* Where the window's near (right-hand) edge should sit. */
        Vector3 nearEdge = bounds.center - right * (halfWidth + sideGap) - forward * towardPlayer;

        /* Face the canvas front toward the player. */
        Vector3 dir = nearEdge - playerCamera.position;
        dir.y = 0f;
        if (dir != Vector3.zero)
            infoCanvas.transform.rotation = Quaternion.LookRotation(dir);

        /* Shift left so the panel's right edge sits at the object's edge. */
        infoCanvas.transform.position = nearEdge - infoCanvas.transform.right * PanelWorldWidth();

        KeepAboveGround();
    }

    static readonly Vector3[] PanelCorners = new Vector3[4];

    void KeepAboveGround()
    {
        RectTransform panel = titleText != null ? titleText.transform.parent as RectTransform : null;
        if (panel == null) return;

        panel.GetWorldCorners(PanelCorners);
        float bottom = Mathf.Min(PanelCorners[0].y, PanelCorners[3].y);

        if (!TryGetGroundHeight(infoCanvas.transform.position, out float groundY)) return;

        float lift = groundY + minHeightAboveGround - bottom;
        if (lift > 0f)
            infoCanvas.transform.position += Vector3.up * lift;
    }

    static readonly RaycastHit[] GroundHits = new RaycastHit[16];

    /* Lowest surface below, ignoring overhead canopies. */
    static bool TryGetGroundHeight(Vector3 around, out float groundY)
    {
        groundY = 0f;
        int count = Physics.RaycastNonAlloc(around + Vector3.up * 5f, Vector3.down, GroundHits, 20f, ~0, QueryTriggerInteraction.Ignore);
        if (count == 0) return false;

        groundY = float.MaxValue;
        for (int i = 0; i < count; i++)
            groundY = Mathf.Min(groundY, GroundHits[i].point.y);
        return true;
    }

    float PanelWorldWidth()
    {
        RectTransform panel = titleText != null ? titleText.transform.parent as RectTransform : null;
        if (panel == null) return 0f;
        return panel.rect.width * panel.lossyScale.x;
    }

    /* Object bounds from colliders, falling back to renderers. */
    static Bounds TargetBounds(Transform target)
    {
        target.GetComponentsInChildren(BoundsColliders);
        bool found = false;
        Bounds bounds = new Bounds(target.position, Vector3.zero);

        foreach (Collider col in BoundsColliders)
        {
            /* Skip triggers except a crop's InfoVolume. */
            if (!col.enabled || (col.isTrigger && col.name != Farmland.InfoVolumeName)) continue;
            if (!found) { bounds = col.bounds; found = true; }
            else bounds.Encapsulate(col.bounds);
        }

        if (found) return bounds;

        target.GetComponentsInChildren(BoundsRenderers);
        foreach (Renderer r in BoundsRenderers)
        {
            /* Skip particle effects. */
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            if (!found) { bounds = r.bounds; found = true; }
            else bounds.Encapsulate(r.bounds);
        }

        return bounds;
    }
}
