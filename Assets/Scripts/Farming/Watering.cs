using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class Watering : MonoBehaviour
{
    public ParticleSystem waterParticles;
    private XRGrabInteractable grabInteractable;
    private bool isHeld = false;
    private AudioSource pourAudio;

    private void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
    }

    private void OnEnable()
    {
        grabInteractable.selectEntered.AddListener(OnGrab);
        grabInteractable.selectExited.AddListener(OnRelease);
    }

    private void OnDisable()
    {
        grabInteractable.selectEntered.RemoveListener(OnGrab);
        grabInteractable.selectExited.RemoveListener(OnRelease);
    }

    private void OnGrab(SelectEnterEventArgs args) => isHeld = true;
    private void OnRelease(SelectExitEventArgs args) => isHeld = false;

    void Update()
    {
        /* Pour logic based on X-axis tilt */
        float tiltAmount = transform.localEulerAngles.x;

        bool pouring = isHeld && tiltAmount > 20 && tiltAmount < 160;
        if (pouring)
        {
            if (!waterParticles.isPlaying) waterParticles.Play();
        }
        else
        {
            if (waterParticles.isPlaying) waterParticles.Stop();
        }

        /* Trickling water while it pours (GameSfx's pour loop) */
        if (pourAudio == null && pouring && GameSfx.Instance != null)
            pourAudio = GameSfx.MakeLoop(gameObject, GameSfx.Instance.waterPourLoop);
        if (pourAudio != null && pourAudio.isPlaying != pouring)
        {
            if (pouring) pourAudio.Play(); else pourAudio.Stop();
        }
    }
}