using UnityEngine;

namespace Fog
{
    /// <summary>
    /// Walks an object round an oval in Play mode, so the interactive fog has something to push in a scene with no character.
    /// </summary>
    [AddComponentMenu("nakatimat/Fog/Fog Stir Demo")]
    public sealed class FogStirDemo : MonoBehaviour
    {
        [Tooltip("Half the width and half the length of the oval, in metres.")]
        [SerializeField] private Vector2 _size = new Vector2(3f, 10f);
        [Tooltip("Metres per second.")]
        [SerializeField, Range(0f, 8f)] private float _speed = 2f;

        private Vector3 _center;
        private float _angle;

        // The object starts on the oval, at its right side.
        private void Awake() => _center = transform.position - new Vector3(_size.x, 0f, 0f);

        private void Update()
        {
            // By the mean radius, so the speed is about the one asked for all the way round.
            _angle += _speed * Time.deltaTime / Mathf.Max(0.1f, (_size.x + _size.y) * 0.5f);
            transform.position = _center + new Vector3(Mathf.Cos(_angle) * _size.x, 0f, Mathf.Sin(_angle) * _size.y);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 center = Application.isPlaying ? _center : transform.position - new Vector3(_size.x, 0f, 0f);
            Gizmos.color = Color.cyan;
            Vector3 previous = center + new Vector3(_size.x, 0f, 0f);
            for (int i = 1; i <= 32; i++)
            {
                float angle = i / 32f * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(angle) * _size.x, 0f, Mathf.Sin(angle) * _size.y);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
