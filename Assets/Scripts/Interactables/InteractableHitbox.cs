using UnityEngine;

namespace ApartmentSim.Interactables
{
    /// <summary>
    /// Attached to collider GameObjects so Physics.Raycast resolves strictly to the owning InteractableTarget.
    /// Walls and non-interactable geometry do not carry this component and naturally block interaction rays.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class InteractableHitbox : MonoBehaviour
    {
        public InteractableTarget target;
    }
}
