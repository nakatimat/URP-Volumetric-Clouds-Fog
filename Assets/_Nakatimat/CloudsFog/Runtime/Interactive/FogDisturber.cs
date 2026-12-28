using System.Collections.Generic;
using UnityEngine;

namespace Fog
{
    /// <summary>
    /// A ball that stirs the interactive fog as it moves: put one on a sword tip or a rolling barrel.
    /// For a character, FogBodyDisturber does all the bones from one place.
    /// </summary>
    [AddComponentMenu("nakatimat/Fog/Fog Disturber")]
    public sealed class FogDisturber : MonoBehaviour, IFogStirrer
    {
        [Tooltip("How far around it the fog is touched, in metres.")]
        [SerializeField, Range(0.05f, 2f)] private float _radius = 0.35f;
        [Tooltip("How hard it pushes the fog away from itself, in metres per second.")]
        [SerializeField, Range(0f, 4f)] private float _push = 0.8f;

        private Vector3 _lastPosition;

        public void AddStirs(List<FogStir> stirs)
        {
            Vector3 position = transform.position;
            stirs.Add(new FogStir { from = _lastPosition, to = position, radius = _radius, push = _push });
            _lastPosition = position;
        }

        private void OnEnable()
        {
            _lastPosition = transform.position;
            FogStirrers.Add(this);
        }

        private void OnDisable() => FogStirrers.Remove(this);

        // Solid, so that clicking it in the Scene view selects the object.
        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.15f);
            Gizmos.DrawSphere(transform.position, _radius);
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, _radius);
        }
    }
}
