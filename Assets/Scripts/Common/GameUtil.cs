using System.Collections;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

/* Small helpers shared by many scripts, so each one doesn't carry its own copy. */

/* Controller buttons/sticks read straight from the XR device. */
public static class XRInput
{
    public static bool Button(XRNode node, InputFeatureUsage<bool> usage) =>
        InputDevices.GetDeviceAtXRNode(node).TryGetFeatureValue(usage, out bool v) && v;

    public static Vector2 Stick(XRNode node) =>
        InputDevices.GetDeviceAtXRNode(node).TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 v) ? v : Vector2.zero;

    public static void Buzz(XRBaseControllerInteractor hand, float amplitude, float duration)
    {
        if (hand != null && amplitude > 0f) hand.SendHapticImpulse(Mathf.Clamp01(amplitude), duration);
    }
}

/* Turns a held button into a one-frame press. Read it every frame. */
public struct ButtonEdge
{
    bool wasDown;

    public bool Pressed(XRNode node, InputFeatureUsage<bool> usage)
    {
        bool down = XRInput.Button(node, usage);
        bool pressed = down && !wasDown;
        wasDown = down;
        return pressed;
    }
}

public static class VectorExt
{
    public static Vector3 Flat(this Vector3 v) { v.y = 0f; return v; }
    public static float FlatDistance(Vector3 a, Vector3 b) => (a - b).Flat().magnitude;
}

/* Moving the XR Origin so the player's camera lands on a given spot. */
public static class RigUtil
{
    /* Origin position that puts the camera at camPos facing camForward. */
    public static void OriginTargetForCameraPose(Transform origin, Transform cam, Vector3 camPos, Vector3 camForward,
                                                 bool includeHeight, out Vector3 originPos, out Quaternion originRot)
    {
        float deltaYaw = Mathf.DeltaAngle(Mathf.Atan2(cam.forward.x, cam.forward.z) * Mathf.Rad2Deg,
                                          Mathf.Atan2(camForward.x, camForward.z) * Mathf.Rad2Deg);
        Vector3 pivot = cam.position;
        Quaternion rot = Quaternion.Euler(0f, deltaYaw, 0f);

        Vector3 offset = camPos - pivot;
        if (!includeHeight) offset.y = 0f;

        originPos = pivot + rot * (origin.position - pivot) + offset;
        originRot = rot * origin.rotation;
    }

    /* Smoothly glides the origin with the CharacterController off. */
    public static IEnumerator Glide(Transform origin, CharacterController cc, Vector3 pos, Quaternion rot, float duration)
    {
        if (cc != null) cc.enabled = false;

        Vector3 startPos = origin.position;
        Quaternion startRot = origin.rotation;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float p = Mathf.Clamp01(t / duration);
            p = p * p * (3f - 2f * p);
            origin.SetPositionAndRotation(Vector3.Lerp(startPos, pos, p), Quaternion.Slerp(startRot, rot, p));
            yield return null;
        }
        origin.SetPositionAndRotation(pos, rot);

        if (cc != null) cc.enabled = true;
    }
}
