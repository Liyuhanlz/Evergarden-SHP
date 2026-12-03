using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR;

/* Moves the player to the shop view point while the shop is open and locks
   movement. B returns them to where they were. */
public class ShopInteractionController : MonoBehaviour
{
    public static ShopInteractionController Instance { get; private set; }

    [Header("Player Rig")]
    public Transform xrOrigin;
    public Transform playerCamera;
    public CharacterController playerCharacterController;

    [Header("Locomotion (disabled while shopping)")]
    public Behaviour[] locomotionProvidersToDisable;

    [Header("Shop View")]
    [Tooltip("Position = where the player stands, forward = which way they face")]
    public Transform shopViewPoint;
    public float transitionDuration = 1f;

    [Header("References")]
    public ShopUI shopUI;
    [Tooltip("The \"Press B to exit\" cue -- lives inside ShopCanvas itself now (below the " +
             "detail panel), so it's a plain GameObject rather than its own separate Canvas")]
    public GameObject exitCueCanvas;

    bool inShopMode = false;
    Vector3 savedOriginPos;
    Quaternion savedOriginRot;
    Coroutine transitionRoutine;

    ButtonEdge bButton;

    public bool IsInShopMode => inShopMode;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (exitCueCanvas != null)
            exitCueCanvas.SetActive(false);
    }

    /* Read every frame so a stale press can't exit right away. */
    void Update()
    {
        if (bButton.Pressed(XRNode.RightHand, CommonUsages.secondaryButton) && inShopMode)
            ExitShop();
    }

    public void EnterShop()
    {
        if (inShopMode || shopViewPoint == null || xrOrigin == null || playerCamera == null) return;

        inShopMode = true;
        savedOriginPos = xrOrigin.position;
        savedOriginRot = xrOrigin.rotation;

        DisableLocomotion();

        RigUtil.OriginTargetForCameraPose(xrOrigin, playerCamera, shopViewPoint.position, shopViewPoint.forward, false,
                                          out Vector3 targetPos, out Quaternion targetRot);

        if (transitionRoutine != null) StopCoroutine(transitionRoutine);
        transitionRoutine = StartCoroutine(TransitionOrigin(targetPos, targetRot, OnEnterShopComplete));
    }

    public void ExitShop()
    {
        if (!inShopMode) return;

        if (shopUI != null) shopUI.Close();
        if (exitCueCanvas != null) exitCueCanvas.SetActive(false);

        if (transitionRoutine != null) StopCoroutine(transitionRoutine);
        transitionRoutine = StartCoroutine(TransitionOrigin(savedOriginPos, savedOriginRot, OnExitShopComplete));
    }

    void OnEnterShopComplete()
    {
        if (shopUI != null) shopUI.Open();
        if (exitCueCanvas != null) exitCueCanvas.SetActive(true);
    }

    void OnExitShopComplete()
    {
        RestoreLocomotion();
        inShopMode = false;
    }

    /* Use the shared LocomotionLock. */
    void DisableLocomotion()
    {
        LocomotionLock.Lock(this, locomotionProvidersToDisable);
    }

    void RestoreLocomotion()
    {
        LocomotionLock.Unlock(this);
    }

    IEnumerator TransitionOrigin(Vector3 targetPos, Quaternion targetRot, Action onComplete)
    {
        yield return RigUtil.Glide(xrOrigin, playerCharacterController, targetPos, targetRot, transitionDuration);
        onComplete?.Invoke();
    }
}
