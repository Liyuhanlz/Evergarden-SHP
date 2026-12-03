using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public enum HintHand { Left, Right }

/* Which control to light up. Primary/Secondary are A/B (right) and X/Y (left). */
public enum HintButton { None, Trigger, Grip, Thumbstick, Primary, Secondary, Menu }

/* Shows a small controller above the player's hand with the needed button
   glowing and a short label. */
public class ControllerHint : MonoBehaviour
{
    public static ControllerHint Instance { get; private set; }

    [Header("Hands")]
    public Transform leftController;
    public Transform rightController;

    [Header("Models (XRI Starter Assets controller FBX)")]
    public GameObject leftModel;
    public GameObject rightModel;

    [Tooltip("Where the floating copy sits, in the hand's local space")]
    public Vector3 modelOffset = new Vector3(0f, 0.11f, 0.03f);

    [Tooltip("Turns the model to match the real controller -- the XRI FBX faces backwards " +
             "out of the box (its own XR Controller prefab turns it 180 degrees the same way)")]
    public Vector3 modelRotation = new Vector3(0f, 180f, 0f);

    [Tooltip("Size of the floating copy relative to the real controller")]
    public float modelScale = 1.6f;

    [Header("Look")]
    public Color glowColor = new Color(1f, 0.78f, 0.15f, 1f);
    [Tooltip("Pulses per second normally / while nudging")]
    public float pulseSpeed = 1.5f;
    public float urgentPulseSpeed = 4f;
    [Tooltip("How much the glowing part swells at the top of a pulse")]
    public float pulseScale = 0f;

    [Tooltip("Model parts to hide on the copy (the generic model has a touchpad Quest controllers don't)")]
    public string[] hiddenParts = { "TouchPad" };

    [Header("Label")]
    public float labelFontSize = 0.35f;
    public Vector3 labelOffset = new Vector3(0f, 0.08f, 0f);
    public Color labelColor = Color.white;

    [Header("Model part names")]
    public string triggerPart = "Trigger";
    public string gripPart = "Bumper";
    public string thumbstickPart = "ThumbStick";
    /* The model's button names are swapped, so A/X lights Button_B. */
    public string primaryPart = "Button_B";
    public string secondaryPart = "Button_A";
    public string menuPart = "Button_Home";

    class Lit
    {
        public Transform part;
        public Vector3 baseScale;
        public Renderer[] renderers;
        public Color[] baseColors;
        public Transform halo;
    }

    [Tooltip("Size of the glowing bubble around the button, in metres (before Model Scale)")]
    public float haloSize = 0.022f;
    Material haloMaterial;

    GameObject leftCopy, rightCopy, activeCopy;
    Transform activeHand;
    TextMeshPro label;
    readonly List<Lit> lit = new List<Lit>();
    bool urgent;
    float pulseClock;
    Transform cam;

    public bool IsShowing => activeCopy != null && activeCopy.activeSelf;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;

        leftCopy = BuildCopy(leftModel, "HintModel_Left");
        rightCopy = BuildCopy(rightModel, "HintModel_Right");

        var labelGo = new GameObject("HintLabel");
        labelGo.transform.SetParent(transform, false);
        label = labelGo.AddComponent<TextMeshPro>();
        label.fontSize = labelFontSize;
        label.alignment = TextAlignmentOptions.Center;
        label.color = labelColor;
        label.outlineWidth = 0.25f;
        label.outlineColor = new Color32(30, 30, 30, 255);
        label.rectTransform.sizeDelta = new Vector2(0.45f, 0.2f);
        label.enableWordWrapping = true;
        labelGo.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    GameObject BuildCopy(GameObject source, string name)
    {
        if (source == null) return null;
        GameObject copy = Instantiate(source, transform);
        copy.name = name;

        /* Purely visual -- nothing on it may be grabbed, hit or poked */
        foreach (Collider c in copy.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (MonoBehaviour b in copy.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(b);

        /* Own material instances so dimming/glowing never touches the asset */
        foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.materials = r.materials;
        }

        foreach (string part in hiddenParts)
        {
            Transform t = FindDeep(copy.transform, part);
            if (t != null) t.gameObject.SetActive(false);
        }

        copy.SetActive(false);
        return copy;
    }

    /* API */
    public void Show(HintHand hand, HintButton button, string text, HintButton second = HintButton.None)
    {
        Hide();

        activeHand = hand == HintHand.Left ? leftController : rightController;
        activeCopy = hand == HintHand.Left ? leftCopy : rightCopy;
        if (activeHand == null) return;

        if (activeCopy != null)
        {
            if (button != HintButton.None || second != HintButton.None)
            {
                activeCopy.SetActive(true);
                Light(activeCopy.transform, button);
                Light(activeCopy.transform, second);
            }
            else
            {
                /* label only (e.g. "stroke the cat") */
                activeCopy = null;
            }
        }

        label.text = text;
        label.gameObject.SetActive(!string.IsNullOrEmpty(text));
        urgent = false;
        pulseClock = 0f;
        Follow();
    }

    public void Hide()
    {
        foreach (Lit l in lit) Restore(l);
        lit.Clear();

        if (leftCopy != null) leftCopy.SetActive(false);
        if (rightCopy != null) rightCopy.SetActive(false);
        if (label != null) label.gameObject.SetActive(false);
        activeCopy = null;
        activeHand = null;
        urgent = false;
    }

    /* Faster, bigger pulse plus a buzz in that hand -- for "you seem stuck" */
    public void SetUrgent(bool on)
    {
        urgent = on;
        if (on) Buzz(activeHand, 0.5f, 0.25f);
    }

    public static void Buzz(Transform hand, float amplitude, float duration)
    {
        if (hand == null) return;
        var controller = hand.GetComponent<XRBaseController>();
        if (controller != null) controller.SendHapticImpulse(amplitude, duration);
    }

    /* Whether the control is being used now. */
    public static bool IsPressed(HintHand hand, HintButton button)
    {
        var node = hand == HintHand.Left ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand;
        switch (button)
        {
            case HintButton.Trigger: return XRInput.Button(node, UnityEngine.XR.CommonUsages.triggerButton);
            case HintButton.Grip: return XRInput.Button(node, UnityEngine.XR.CommonUsages.gripButton);
            case HintButton.Primary: return XRInput.Button(node, UnityEngine.XR.CommonUsages.primaryButton);
            case HintButton.Secondary: return XRInput.Button(node, UnityEngine.XR.CommonUsages.secondaryButton);
            case HintButton.Menu: return XRInput.Button(node, UnityEngine.XR.CommonUsages.menuButton);
            case HintButton.Thumbstick: return XRInput.Stick(node).magnitude > 0.5f;
            default: return false;
        }
    }

    public Transform HandTransform(HintHand hand) => hand == HintHand.Left ? leftController : rightController;

    /* Internals */
    void Light(Transform root, HintButton button)
    {
        string partName = PartName(button);
        if (partName == null) return;

        Transform part = FindDeep(root, partName);
        if (part == null)
        {
            Debug.LogWarning("[ControllerHint] No part named '" + partName + "' on " + root.name);
            return;
        }

        var l = new Lit
        {
            part = part,
            baseScale = part.localScale,
            renderers = part.GetComponentsInChildren<Renderer>(true)
        };
        l.halo = MakeHalo(part, l.renderers);
        l.baseColors = new Color[l.renderers.Length];
        for (int i = 0; i < l.renderers.Length; i++)
        {
            Material m = l.renderers[i].material;
            l.baseColors[i] = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor")
                            : m.HasProperty("_Color") ? m.color : Color.white;
            m.EnableKeyword("_EMISSION");
        }
        lit.Add(l);
    }

    /* A see-through bubble around the button to press. */
    Transform MakeHalo(Transform part, Renderer[] renderers)
    {
        if (haloMaterial == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) return null;
            haloMaterial = new Material(sh);
            /* transparent */
            haloMaterial.SetFloat("_Surface", 1f);
            haloMaterial.SetFloat("_Blend", 0f);
            haloMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            haloMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            haloMaterial.SetInt("_ZWrite", 0);
            haloMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            haloMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            Color c = glowColor; c.a = 0.45f;
            haloMaterial.SetColor("_BaseColor", c);
        }

        Vector3 centre = part.position;
        if (renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            centre = b.center;
        }

        GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        halo.name = "HintHalo";
        Destroy(halo.GetComponent<Collider>());
        var mr = halo.GetComponent<Renderer>();
        mr.sharedMaterial = haloMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        halo.transform.SetParent(part.parent != null ? part.parent : part, false);
        halo.transform.position = centre;
        return halo.transform;
    }

    void Restore(Lit l)
    {
        if (l.halo != null) Destroy(l.halo.gameObject);
        if (l.part == null) return;
        l.part.localScale = l.baseScale;
        for (int i = 0; i < l.renderers.Length; i++)
            Tint(l.renderers[i].material, l.baseColors[i], Color.black);
    }

    static void Tint(Material m, Color baseColor, Color emission)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission);
    }

    string PartName(HintButton b)
    {
        switch (b)
        {
            case HintButton.Trigger: return triggerPart;
            case HintButton.Grip: return gripPart;
            case HintButton.Thumbstick: return thumbstickPart;
            case HintButton.Primary: return primaryPart;
            case HintButton.Secondary: return secondaryPart;
            case HintButton.Menu: return menuPart;
            default: return null;
        }
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform c in root)
        {
            Transform hit = FindDeep(c, name);
            if (hit != null) return hit;
        }
        return null;
    }

    void LateUpdate()
    {
        if (activeHand == null) return;

        Follow();

        /* Works while paused too (the pause menu stops Time.timeScale) */
        pulseClock += Time.unscaledDeltaTime * (urgent ? urgentPulseSpeed : pulseSpeed);
        float p = 0.5f + 0.5f * Mathf.Sin(pulseClock * Mathf.PI * 2f);
        float swell = 1f + pulseScale * p * (urgent ? 1.6f : 1f);

        foreach (Lit l in lit)
        {
            if (l.part == null) continue;
            l.part.localScale = l.baseScale * swell;
            if (l.halo != null)
            {
                float parentScale = l.halo.parent != null ? l.halo.parent.lossyScale.x : 1f;
                float size = haloSize * modelScale * (0.75f + 0.5f * p) * (urgent ? 1.4f : 1f);
                l.halo.localScale = Vector3.one * (size / Mathf.Max(parentScale, 0.0001f));
            }
            for (int i = 0; i < l.renderers.Length; i++)
                Tint(l.renderers[i].material,
                     Color.Lerp(l.baseColors[i], glowColor, 0.35f + 0.65f * p),
                     glowColor * (0.6f + 1.8f * p));
        }
    }

    void Follow()
    {
        if (cam == null && Camera.main != null) cam = Camera.main.transform;

        Vector3 anchor = activeHand.TransformPoint(modelOffset);

        if (activeCopy != null)
        {
            activeCopy.transform.SetPositionAndRotation(anchor, activeHand.rotation * Quaternion.Euler(modelRotation));
            activeCopy.transform.localScale = Vector3.one * modelScale;
        }

        if (label != null && label.gameObject.activeSelf)
        {
            label.transform.position = anchor + labelOffset;
            if (cam != null)
            {
                Vector3 away = label.transform.position - cam.position;
                if (away.sqrMagnitude > 0.0001f)
                    label.transform.rotation = Quaternion.LookRotation(away);
            }
        }
    }
}
