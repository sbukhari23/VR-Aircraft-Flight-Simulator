using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace AeroSimVR.XR
{
    [RequireComponent(typeof(XRSimpleInteractable))]
    public sealed class CockpitProofButton : MonoBehaviour
    {
        public Renderer indicator;
        public Material offMaterial;
        public Material onMaterial;
        public bool IsOn { get; private set; }
        public int InteractionCount { get; private set; }
        XRSimpleInteractable interactable;

        void Awake() => interactable = GetComponent<XRSimpleInteractable>();
        void OnEnable() => interactable.selectEntered.AddListener(OnSelect);
        void OnDisable() => interactable.selectEntered.RemoveListener(OnSelect);

        void OnSelect(SelectEnterEventArgs args)
        {
            Toggle();
            if (args.interactorObject is XRBaseInputInteractor input)
                input.SendHapticImpulse(0.35f, 0.06f);
        }

        public void Toggle()
        {
            IsOn = !IsOn;
            InteractionCount++;
            if (indicator != null) indicator.sharedMaterial = IsOn ? onMaterial : offMaterial;
        }
    }
}
