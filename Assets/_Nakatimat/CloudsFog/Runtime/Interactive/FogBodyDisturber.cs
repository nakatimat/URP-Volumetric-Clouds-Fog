using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fog
{
    /// <summary>
    /// Stirs the interactive fog with a whole body from one place: drag the bones in, set one radius and one push for all of them,
    /// and fine tune a single bone only where it needs it. Nothing is created on the bones.
    /// </summary>
    [AddComponentMenu("nakatimat/Fog/Fog Body Disturber")]
    public sealed class FogBodyDisturber : MonoBehaviour, IFogStirrer
    {
        [Serializable]
        public sealed class Part
        {
            // First, so the Inspector titles the element with it.
            public string name;
            [Tooltip("Every bone of this part, both hands for example: they share the same settings.")]
            public List<Transform> bones = new List<Transform>();
            [Tooltip("Times the general radius.")]
            [Range(0.2f, 3f)] public float radiusScale = 1f;
            [Tooltip("Times the general push.")]
            [Range(0f, 3f)] public float pushScale = 1f;

            internal readonly List<Vector3> lastPositions = new List<Vector3>();

            internal void Remember()
            {
                lastPositions.Clear();
                foreach (Transform bone in bones) { lastPositions.Add(bone != null ? bone.position : Vector3.zero); }
            }
        }

        [Tooltip("How far around each bone the fog is touched, in metres.")]
        [SerializeField, Range(0.05f, 2f)] private float _radius = 0.3f;
        [Tooltip("How hard each bone pushes the fog away, in metres per second.")]
        [SerializeField, Range(0f, 4f)] private float _push = 1f;
        [SerializeField] private List<Part> _parts = new List<Part>();
        [SerializeField] private Color _gizmoColor = new Color(0.4f, 0.8f, 1f, 1f);

        public IReadOnlyList<Part> Parts => _parts;
        public float RadiusOf(Part part) => _radius * part.radiusScale;

        public void AddStirs(List<FogStir> stirs)
        {
            for (int i = 0; i < _parts.Count; i++) { AddPart(_parts[i], stirs); }
        }

        private void AddPart(Part part, List<FogStir> stirs)
        {
            // A bone was added or taken out in the Inspector.
            if (part.lastPositions.Count != part.bones.Count) { part.Remember(); }
            for (int i = 0; i < part.bones.Count; i++)
            {
                Transform bone = part.bones[i];
                if (bone == null) { continue; }
                Vector3 position = bone.position;
                stirs.Add(new FogStir { from = part.lastPositions[i], to = position, radius = RadiusOf(part), push = _push * part.pushScale });
                part.lastPositions[i] = position;
            }
        }

        private void OnEnable()
        {
            foreach (Part part in _parts) { part.Remember(); }
            FogStirrers.Add(this);
        }

        private void OnDisable() => FogStirrers.Remove(this);

        // Solid, so that clicking a ball in the Scene view selects the object that holds this component.
        private void OnDrawGizmos()
        {
            foreach (Part part in _parts)
            {
                foreach (Transform bone in part.bones)
                {
                    if (bone == null) { continue; }
                    Gizmos.color = new Color(_gizmoColor.r, _gizmoColor.g, _gizmoColor.b, 0.15f);
                    Gizmos.DrawSphere(bone.position, RadiusOf(part));
                    Gizmos.color = new Color(_gizmoColor.r, _gizmoColor.g, _gizmoColor.b, 0.6f);
                    Gizmos.DrawWireSphere(bone.position, RadiusOf(part));
                }
            }
        }
    }
}
