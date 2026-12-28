using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Fog
{
    /// <summary>
    /// A box of ground fog that reacts to fog stirrers and to blasts. It is simulated on a fine grid seen from above, on the graphics card
    /// (InteractiveFog.compute) and drawn by its own march (InteractiveFogRender.shader), lit by the sun and the lamps.
    /// The object's position is the middle of the floor of the box. With a target to follow, the box moves with it, and with a
    /// terrain the fog lies on its hills instead of on a flat floor.
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("nakatimat/Fog/Interactive Fog")]
    public sealed class InteractiveFog : MonoBehaviour
    {
        private const int MaxDisturbers = 32;
        // The pressure of the last step is the first guess of this one, so few rounds are enough.
        private const int PressurePasses = 12;
        private const int Group = 8;
        private const float WaveSeconds = 0.3f;
        private const int WideMapCells = 512;

        [Header("Box")]
        [Tooltip("Width, height and depth, in metres.")]
        [SerializeField] private Vector3 _size = new Vector3(16f, 2.4f, 16f);
        [Tooltip("The size of a cell of the floor grid, in metres. Smaller shows finer swirls and costs more.")]
        [SerializeField, Range(0.03f, 0.3f)] private float _cell = 0.064f;

        [Header("Open ground (leave empty for a room)")]
        [Tooltip("The box stays centred on this, moving in whole cells so the fog stays put on the ground.")]
        [SerializeField] private Transform _follow;
        [Tooltip("The fog lies on the heights of this terrain.")]
        [SerializeField] private Terrain _terrain;
        [Tooltip("A picture of the whole terrain: white where fog may stand, black where not (roads, for example).")]
        [SerializeField] private Texture2D _mask;
        [Tooltip("The camera: the fog is drawn mostly ahead of where it looks. Empty: centred on the target.")]
        [SerializeField] private Transform _view;
        [Tooltip("Width of the area the fog is drawn over in the open, in metres. Only the part near the target reacts.")]
        [SerializeField, Range(32f, 256f)] private float _viewRange = 120f;
        [Tooltip("Metres over which the swept places fade back at the sides of a following box.")]
        [SerializeField, Range(0f, 8f)] private float _edgeFade = 4f;

        [Header("Fog")]
        [Tooltip("How thick the fog at the floor is (per metre).")]
        [SerializeField, Range(0f, 10f)] private float _density = 3f;
        [Tooltip("How high the fog layer reaches, in metres.")]
        [SerializeField, Range(0.1f, 2f)] private float _layerHeight = 0.4f;
        [Tooltip("How much of the floor has fog over it: the rest are openings where the floor shows.")]
        [SerializeField, Range(0.05f, 0.95f)] private float _coverage = 0.6f;
        [Tooltip("Roughly how wide a bank of fog and the openings between them are, in metres.")]
        [SerializeField, Range(0.5f, 8f)] private float _bankSize = 2.4f;

        [Header("Look")]
        [Tooltip("The colour of this fog, over the light that reaches it. Above 1 brightens it, for open sky. Alpha fades it.")]
        [SerializeField, ColorUsage(true, true)] private Color _color = new Color(0.86f, 0.89f, 0.94f);
        [Tooltip("Light the fog gives off by itself, so it reads in the dark. 0 is physically honest.")]
        [SerializeField, Range(0f, 1f)] private float _glow = 0.06f;
        [Tooltip("How ragged the fog is: 0 is smooth banks, 1 is torn wisps.")]
        [SerializeField, Range(0f, 1f)] private float _wisps = 0.5f;

        [Header("Movement")]
        [Tooltip("How fast a cleared place fills again, per second.")]
        [SerializeField, Range(0.02f, 3f)] private float _refill = 0.3f;
        [Tooltip("How fast the moving fog calms down, per second.")]
        [SerializeField, Range(0f, 4f)] private float _slowing = 2.2f;
        [Tooltip("The wind of the room, in metres per second: the fog drifts and curls with nobody near.")]
        [SerializeField, Range(0f, 0.8f)] private float _drift = 0.14f;
        [Tooltip("How fast a moving body empties the space it takes.")]
        [SerializeField, Range(0f, 30f)] private float _clearing = 22f;
        [Tooltip("How much fog heaps up ahead of a moving body, the sense of pushing it. 0 is none.")]
        [SerializeField, Range(0f, 2f)] private float _heap = 0.2f;
        [Tooltip("How far a moving body carries the banks and wisps with it: what reads as pushing. 0 leaves the drawing still.")]
        [SerializeField, Range(0f, 3f)] private float _drag = 0.6f;

        [Tooltip("How strongly the whirls are kept alive.")]
        [SerializeField, Range(0f, 60f)] private float _swirl = 5f;

        [HideInInspector] [SerializeField] private ComputeShader _simulation;
        [HideInInspector] [SerializeField] private Texture3D _noise;

        [StructLayout(LayoutKind.Sequential)]
        private struct Stirrer
        {
            public Vector3 from;
            public float radius;
            public Vector3 to;
            public float push;
            public Vector3 velocity;
            public float burst;
        }

        private readonly Stirrer[] _stirrers = new Stirrer[MaxDisturbers];
        private struct Wave
        {
            public Vector3 position;
            public float radius;
            public float strength;
            public float age;
        }

        private readonly List<Wave> _waves = new List<Wave>();
        private readonly List<FogStir> _stirs = new List<FogStir>(MaxDisturbers);
        private RenderTexture _state, _next, _pressure, _pressureNext, _divergence, _map, _dragged, _draggedNext;
        private GraphicsBuffer _buffer;
        private Vector2Int _cells;
        private bool _isDirty = true;
        private Vector3 _center;
        private Vector2 _mapMin;

        // The lowest corner of the box. Over a terrain it reaches from its lowest to its highest ground.
        private Vector3 Min
        {
            get
            {
                Vector3 min = _center - new Vector3(_size.x * 0.5f, 0f, _size.z * 0.5f);
                if (_terrain != null) { min.y = _terrain.transform.position.y - 1f; }
                return min;
            }
        }

        private float Height => _terrain != null ? _terrain.terrainData.size.y + 3f : _size.y;

        /// <summary>The grid: wind along x and z, then what is left of the low and the high layer. For looking into the simulation.</summary>
        public RenderTexture State => _state;

        /// <summary>A ring that sweeps outwards to this radius, for a jump, a landing or a heavy hit.</summary>
        public void Burst(Vector3 position, float radius, float strength)
        {
            _waves.Add(new Wave { position = position, radius = radius, strength = strength });
        }

        /// <summary>Runs the fog by hand, to try it outside Play mode.</summary>
        public void Step(float seconds)
        {
            if (!Prepare()) { return; }
            Recenter();
            Simulate(seconds);
        }

#if UNITY_EDITOR
        // No reset here: values changed in the Inspector show at once, over the fog as it is.
        private void OnValidate()
        {
            if (_simulation == null)
            {
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets("InteractiveFog t:ComputeShader"))
                {
                    _simulation = UnityEditor.AssetDatabase.LoadAssetAtPath<ComputeShader>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                }
            }
            if (_noise == null)
            {
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets("CloudsNoise3D t:Texture3D"))
                {
                    _noise = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture3D>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                }
            }
        }
#endif

        // Shown from the start: outside Play mode LateUpdate only runs when something changes, and the editor must look like the game.
        private void OnEnable()
        {
            _isDirty = true;
            _center = Target();
            if (Prepare()) { Share(); }
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat("_InteractiveFogOn", 0f);
            Release();
        }

        private void LateUpdate()
        {
            if (!Prepare()) { return; }
            Recenter();
            if (Application.isPlaying && Time.deltaTime > 0f) { Simulate(Mathf.Min(Time.deltaTime, 1f / 30f)); }
            Share();
        }

        private bool Prepare()
        {
            if (_simulation == null || _noise == null || !SystemInfo.supportsComputeShaders) { return false; }
            var cells = new Vector2Int(Cells(_size.x), Cells(_size.z));
            bool isMapStale = _map != null && _map.width != (_follow != null ? WideMapCells : cells.x);
            if (_state == null || cells != _cells || isMapStale)
            {
                Release();
                _cells = cells;
                _state = Field(GraphicsFormat.R16G16B16A16_SFloat);
                _next = Field(GraphicsFormat.R16G16B16A16_SFloat);
                _pressure = Field(GraphicsFormat.R32_SFloat);
                _pressureNext = Field(GraphicsFormat.R32_SFloat);
                _divergence = Field(GraphicsFormat.R16G16_SFloat);
                _dragged = Field(GraphicsFormat.R16G16_SFloat);
                _draggedNext = Field(GraphicsFormat.R16G16_SFloat);
                Vector2Int mapCells = MapCells;
                _map = Field(mapCells.x, mapCells.y, GraphicsFormat.R16G16B16A16_SFloat);
                _buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, MaxDisturbers, Marshal.SizeOf<Stirrer>());
                _isDirty = true;
            }
            if (_isDirty)
            {
                _center = Target();
                SetBox(0f);
                Run("Reset", ("_StateOut", _state), ("_DragOut", _dragged));
                _isDirty = false;
            }
            return true;
        }

        private int Cells(float length) => Mathf.Clamp(Mathf.RoundToInt(length / _cell / Group) * Group, Group, 512);

        private Vector2 MapSize => _follow != null ? new Vector2(_viewRange, _viewRange) : new Vector2(_size.x, _size.z);

        private Vector2Int MapCells => _follow != null ? new Vector2Int(WideMapCells, WideMapCells) : _cells;

        private RenderTexture Field(GraphicsFormat format) => Field(_cells.x, _cells.y, format);

        private RenderTexture Field(int width, int height, GraphicsFormat format)
        {
            var texture = new RenderTexture(width, height, 0, format)
            {
                enableRandomWrite = true,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();
            return texture;
        }

        // Where the drawn area lies: ahead of the camera, so what is in sight is there from the start. It moves in whole texels,
        // and the banks belong to the ground, so nothing shifts or pops as it moves.
        private void PlaceMap()
        {
            Vector2 size = MapSize;
            var center = new Vector2(_center.x, _center.z);
            if (_follow != null)
            {
                if (_view != null)
                {
                    Vector3 ahead = Vector3.ProjectOnPlane(_view.forward, Vector3.up).normalized * (_viewRange * 0.35f);
                    center = new Vector2(_view.position.x + ahead.x, _view.position.z + ahead.z);
                }
                float texel = size.x / WideMapCells;
                center = new Vector2(Mathf.Round(center.x / texel) * texel, Mathf.Round(center.y / texel) * texel);
            }
            _mapMin = center - size * 0.5f;
            _simulation.SetVector("_MapMin", _mapMin);
            _simulation.SetVector("_MapSize", size);
            _simulation.SetVector("_MapCells", (Vector2)MapCells);
        }

        // Where the box should be: on the target, snapped to whole cells.
        private Vector3 Target()
        {
            if (_follow == null) { return transform.position; }
            float cell = _size.x / Mathf.Max(1, Cells(_size.x));
            Vector3 position = _follow.position;
            return new Vector3(Mathf.Round(position.x / cell) * cell, transform.position.y, Mathf.Round(position.z / cell) * cell);
        }

        private void Recenter()
        {
            Vector3 target = Target();
            if (target == _center) { return; }
            Vector3 moved = target - _center;
            _center = target;
            if (_follow == null) { return; }

            SetBox(0f);
            _simulation.SetInts("_Shift", Mathf.RoundToInt(moved.x / (_size.x / _cells.x)), Mathf.RoundToInt(moved.z / (_size.z / _cells.y)));
            Run("Scroll", ("_State", _state), ("_StateOut", _next), ("_Drag", _dragged), ("_DragOut", _draggedNext));
            (_state, _next) = (_next, _state);
            (_dragged, _draggedNext) = (_draggedNext, _dragged);
        }

        // The kernels that need to know where the ground is.
        private void SetGround()
        {
            bool hasTerrain = _terrain != null;
            _simulation.SetFloat("_HasTerrain", hasTerrain ? 1f : 0f);
            _simulation.SetFloat("_Floor", transform.position.y);
            _simulation.SetFloat("_EdgeFade", _follow != null ? _edgeFade : 0f);
            if (hasTerrain)
            {
                TerrainData data = _terrain.terrainData;
                _simulation.SetVector("_TerrainMin", _terrain.transform.position);
                _simulation.SetVector("_TerrainSize", new Vector4(data.size.x, data.size.y, data.size.z, data.heightmapResolution));
            }
            Texture heights = hasTerrain ? (Texture)_terrain.terrainData.heightmapTexture : Texture2D.blackTexture;
            foreach (string kernelName in new[] { "Advect", "Divergence", "Shape" })
            {
                int kernel = _simulation.FindKernel(kernelName);
                _simulation.SetTexture(kernel, "_TerrainHeights", heights);
                if (kernelName == "Shape") { _simulation.SetTexture(kernel, "_Mask", _mask != null ? _mask : Texture2D.whiteTexture); }
            }
        }

        private void SetBox(float step)
        {
            _simulation.SetVector("_Cells", (Vector2)_cells);
            _simulation.SetVector("_BoxMin", Min);
            _simulation.SetVector("_BoxSize", _size);
            _simulation.SetFloat("_Step", step);
            SetGround();
            _simulation.SetFloat("_Clock", Application.isPlaying ? Time.time : 0f);
            _simulation.SetVector("_Behaviour", new Vector4(_refill, _slowing, _layerHeight, _heap));
            _simulation.SetVector("_Flow", new Vector4(_drift, _drag, _clearing, _swirl));
        }

        private void Simulate(float step)
        {
            SetBox(step);
            int count = CollectStirrers(step);
            _buffer.SetData(_stirrers);
            _simulation.SetInt("_DisturberCount", count);

            _simulation.SetBuffer(_simulation.FindKernel("Advect"), "_Disturbers", _buffer);
            Run("Advect", ("_State", _state), ("_StateOut", _next), ("_Drag", _dragged), ("_DragOut", _draggedNext));
            (_dragged, _draggedNext) = (_draggedNext, _dragged);
            _simulation.SetBuffer(_simulation.FindKernel("Divergence"), "_Disturbers", _buffer);
            Run("Divergence", ("_State", _next), ("_DivergenceOut", _divergence));
            for (int i = 0; i < PressurePasses; i++)
            {
                Run("Jacobi", ("_Pressure", _pressure), ("_Divergences", _divergence), ("_PressureOut", _pressureNext));
                (_pressure, _pressureNext) = (_pressureNext, _pressure);
            }
            Run("Project", ("_State", _next), ("_Pressure", _pressure), ("_Divergences", _divergence), ("_StateOut", _state));
        }

        // The stirrers in the scene, plus the rings still spreading.
        private int CollectStirrers(float step)
        {
            int count = 0;
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                Wave wave = _waves[i];
                wave.age += step;
                _waves[i] = wave;
                float progress = Mathf.Clamp01(wave.age / WaveSeconds);
                if (count < MaxDisturbers) { _stirrers[count++] = Ring(wave, progress); }
                if (progress >= 1f) { _waves.RemoveAt(i); }
            }

            FogStirrers.Collect(_stirs);
            for (int i = 0; i < _stirs.Count && count < MaxDisturbers; i++)
            {
                FogStir stir = _stirs[i];
                // A teleport is not a punch.
                if ((stir.to - stir.from).sqrMagnitude > 1f) { stir.from = stir.to; }
                _stirrers[count++] = new Stirrer
                {
                    from = stir.from,
                    to = stir.to,
                    radius = stir.radius,
                    push = stir.push,
                    velocity = Vector3.ClampMagnitude((stir.to - stir.from) / step, 8f),
                };
            }
            return count;
        }

        // The front starts near the body and slows as it spreads, losing strength. The shader puts it at 0.8 of the radius.
        private static Stirrer Ring(Wave wave, float progress)
        {
            float front = Mathf.Lerp(0.2f, 1f, 1f - (1f - progress) * (1f - progress)) * wave.radius;
            return new Stirrer
            {
                from = wave.position,
                to = wave.position,
                radius = front * 1.25f,
                burst = wave.strength * (1f - 0.6f * progress),
            };
        }

        private void Run(string kernelName, params (string name, Texture texture)[] textures)
        {
            int kernel = _simulation.FindKernel(kernelName);
            foreach ((string name, Texture texture) in textures) { _simulation.SetTexture(kernel, name, texture); }
            _simulation.Dispatch(kernel, _cells.x / Group, _cells.y / Group, 1);
        }

        // What the fog shader reads. The map is redrawn every frame, so the banks drift and a value changed by hand shows at once.
        private void Share()
        {
            SetBox(0f);
            PlaceMap();
            Vector2 air = new Vector2(0.86f, 0.51f) * _drift;
            // A tile of the noise holds about two banks.
            _simulation.SetVector("_Banks", new Vector4(Threshold(_coverage), 0.5f / _bankSize, air.x, air.y));
            _simulation.SetTexture(_simulation.FindKernel("Shape"), "_FogNoise", _noise);
            int shape = _simulation.FindKernel("Shape");
            _simulation.SetTexture(shape, "_State", _state);
            _simulation.SetTexture(shape, "_Map", _map);
            _simulation.SetTexture(shape, "_Drag", _dragged);
            _simulation.Dispatch(shape, _map.width / Group, _map.height / Group, 1);
            Shader.SetGlobalTexture("_InteractiveFogMap", _map);
            Shader.SetGlobalTexture("_InteractiveFogDrag", _dragged);
            // Corner of the simulated box and one over its size, on the floor plan.
            Shader.SetGlobalVector("_InteractiveFogDragBox", new Vector4(Min.x, Min.z, 1f / _size.x, 1f / _size.z));
            Shader.SetGlobalVector("_InteractiveFogMin", new Vector3(_mapMin.x, Min.y, _mapMin.y));
            Shader.SetGlobalVector("_InteractiveFogInverseSize", new Vector3(1f / MapSize.x, 1f / Height, 1f / MapSize.y));
            Shader.SetGlobalVector("_InteractiveFogLook", new Vector4(_density, _layerHeight, _glow, _wisps));
            Shader.SetGlobalColor("_InteractiveFogColor", _color);
            Shader.SetGlobalVector("_InteractiveFogWind", air);
            Shader.SetGlobalFloat("_InteractiveFogOn", 1f);
        }

        // The value of the bank noise that this fraction of the floor goes above (measured on CloudsNoise3D).
        private static float Threshold(float coverage)
        {
            float[] fractions = { 0.05f, 0.25f, 0.4f, 0.5f, 0.6f, 0.75f, 0.95f };
            float[] values = { 0.643f, 0.564f, 0.527f, 0.505f, 0.482f, 0.444f, 0.360f };
            for (int i = 1; i < fractions.Length; i++)
            {
                if (coverage <= fractions[i])
                {
                    return Mathf.Lerp(values[i - 1], values[i], Mathf.InverseLerp(fractions[i - 1], fractions[i], coverage));
                }
            }
            return values[values.Length - 1];
        }

        private void Release()
        {
            foreach (RenderTexture texture in new[] { _state, _next, _pressure, _pressureNext, _divergence, _map, _dragged, _draggedNext })
            {
                if (texture != null) { texture.Release(); DestroyImmediate(texture); }
            }
            _state = _next = _pressure = _pressureNext = _divergence = _map = _dragged = _draggedNext = null;
            _buffer?.Release();
            _buffer = null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.35f);
            Vector3 center = _follow != null ? _follow.position : transform.position;
            Gizmos.DrawWireCube(center + Vector3.up * (_size.y * 0.5f), _size);
        }
    }
}
