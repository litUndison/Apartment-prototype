using System;
using System.Collections.Generic;
using UnityEngine;

namespace ApartmentSim.Core
{
    public enum DynamicDoorGate
    {
        None = 0,
        Wardrobe = 1,
        BathroomDoor = 2,
        ToiletDoor = 3
    }

    [Serializable]
    public struct Box2DCollider
    {
        public string label;
        public float minX;
        public float maxX;
        public float minZ;
        public float maxZ;
        public DynamicDoorGate gate;
    }

    /// <summary>
    /// Stores 2D AABB movement colliders for smooth circle-vs-AABB sliding collision,
    /// mirroring game.colliders and _collidesAt() from js/main.js.
    /// </summary>
    public class ColliderRegistry : MonoBehaviour
    {
        public List<Box2DCollider> colliders = new();

        public void Clear() => colliders.Clear();

        /// <summary>
        /// Registers a 2D movement collider from Unity world bounds.
        /// </summary>
        public void AddUnityBounds(string label, float minX, float maxX, float minZ, float maxZ, DynamicDoorGate gate = DynamicDoorGate.None)
        {
            colliders.Add(new Box2DCollider
            {
                label = label,
                minX = Mathf.Min(minX, maxX),
                maxX = Mathf.Max(minX, maxX),
                minZ = Mathf.Min(minZ, maxZ),
                maxZ = Mathf.Max(minZ, maxZ),
                gate = gate
            });
        }

        public bool CollidesAt(float x, float z, float radius, ApartmentState state)
        {
            float rSq = radius * radius;
            for (int i = 0; i < colliders.Count; i++)
            {
                Box2DCollider c = colliders[i];
                if (!IsGateActive(c.gate, state)) continue;

                float closestX = Mathf.Clamp(x, c.minX, c.maxX);
                float closestZ = Mathf.Clamp(z, c.minZ, c.maxZ);
                float dx = x - closestX;
                float dz = z - closestZ;
                if (dx * dx + dz * dz < rSq)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsGateActive(DynamicDoorGate gate, ApartmentState state)
        {
            if (state == null) return true;
            return gate switch
            {
                DynamicDoorGate.Wardrobe => !state.wardrobeOpen,
                DynamicDoorGate.BathroomDoor => !state.bathroomDoorOpen,
                DynamicDoorGate.ToiletDoor => !state.toiletDoorOpen,
                _ => true
            };
        }
    }
}
