using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace FireCA
{
    /// <summary>
    /// The Enclosed Mask (docs/decisions.md, decision D48): the texture that marks each cell with no fuel that the
    /// burned ground surrounds. The display draws such a cell as burned. The Spread Solver does not read the mask.
    /// A group is a set of cells with no fuel that touch on an edge. A group is enclosed when no burnable cell
    /// next to it is unburned at the Sim Clock value. A group that touches the edge of the Fire Grid is never enclosed.
    /// </summary>
    public sealed class EnclosedMask : IDisposable
    {
        /// <summary>The largest count of groups. A Scenario with more groups leaves the last groups out.</summary>
        public const int MaxGroups = 65534;
        /// <summary>The shortest time between two updates of the mask in the frame loop, s of real time.</summary>
        public const float UpdatePeriodS = 0.2f;

        static readonly int EnclosedId = Shader.PropertyToID("_FireCA_Enclosed");

        readonly ComputeShader _cs;
        readonly int _clear, _mark, _write;
        readonly int _cells;
        readonly Texture2D _groups;
        readonly RenderTexture _mask;
        readonly ComputeBuffer _open;
        double _lastClock = double.NaN;
        long _lastIgnited = -1;
        int _lastSerial = -1;
        float _lastUpdate = float.NegativeInfinity;

        /// <summary>The count of the groups that can be enclosed.</summary>
        public int GroupCount { get; }
        /// <summary>The mask: 1 in an enclosed cell, 0 in every other cell.</summary>
        public RenderTexture Mask => _mask;

        public EnclosedMask(ComputeShader compute, byte[] fuel, int cells)
        {
            _cs = compute;
            _cells = cells;
            _clear = compute.FindKernel("EnclosedClearKernel");
            _mark = compute.FindKernel("EnclosedMarkKernel");
            _write = compute.FindKernel("EnclosedWriteKernel");
            ushort[] groups = LabelGroups(fuel, cells, out int count);
            GroupCount = count;
            _groups = new Texture2D(cells, cells, GraphicsFormat.R16_UNorm, TextureCreationFlags.None)
            {
                name = "FireCA Enclosed Groups", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            _groups.SetPixelData(groups, 0);
            _groups.Apply(false, true);
            _mask = new RenderTexture(cells, cells, 0, GraphicsFormat.R8_UNorm)
            {
                name = "FireCA Enclosed Mask", enableRandomWrite = true, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            _mask.Create();
            _open = new ComputeBuffer(Mathf.Max(count + 1, 64), sizeof(uint));
            Shader.SetGlobalTexture(EnclosedId, _mask);
            // The mask starts with no enclosed cell.
            RenderTexture before = RenderTexture.active;
            Graphics.SetRenderTarget(_mask);
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = before;
        }

        /// <summary>
        /// Gives each cell with no fuel the number of its group, from 1. A burnable cell has 0. A cell of a group
        /// that touches the edge of the grid has 0, and so does a cell of a group past MaxGroups. Two cells are in
        /// one group when a path of cells with no fuel joins them through cell edges.
        /// </summary>
        public static ushort[] LabelGroups(byte[] fuel, int cells, out int count)
        {
            var groups = new ushort[cells * cells];
            var seen = new bool[cells * cells];
            var stack = new int[1024];
            var members = new int[1024];
            count = 0;
            for (int start = 0; start < fuel.Length && start < groups.Length; start++)
            {
                if (seen[start] || FuelCodes.IsBurnable(fuel[start])) continue;
                int top = 0, size = 0;
                bool atEdge = false;
                stack[top++] = start;
                seen[start] = true;
                while (top > 0)
                {
                    int index = stack[--top];
                    if (size == members.Length) Array.Resize(ref members, size * 2);
                    members[size++] = index;
                    int i = index % cells, j = index / cells;
                    if (i == 0 || j == 0 || i == cells - 1 || j == cells - 1) atEdge = true;
                    if (top + 4 > stack.Length) Array.Resize(ref stack, stack.Length * 2);
                    if (i > 0 && !seen[index - 1] && !FuelCodes.IsBurnable(fuel[index - 1])) { seen[index - 1] = true; stack[top++] = index - 1; }
                    if (i < cells - 1 && !seen[index + 1] && !FuelCodes.IsBurnable(fuel[index + 1])) { seen[index + 1] = true; stack[top++] = index + 1; }
                    if (j > 0 && !seen[index - cells] && !FuelCodes.IsBurnable(fuel[index - cells])) { seen[index - cells] = true; stack[top++] = index - cells; }
                    if (j < cells - 1 && !seen[index + cells] && !FuelCodes.IsBurnable(fuel[index + cells])) { seen[index + cells] = true; stack[top++] = index + cells; }
                }
                if (atEdge || count >= MaxGroups) continue;
                count++;
                for (int k = 0; k < size; k++) groups[members[k]] = (ushort)count;
            }
            return groups;
        }

        /// <summary>
        /// Updates the mask in the frame loop: only after a change of the Sim Clock or of the fire, and not more
        /// often than UpdatePeriodS.
        /// </summary>
        public void Update(SpreadSolver spread, TextureRegistry registry, double clockSeconds, int fireSerial)
        {
            if (GroupCount == 0) return;
            if (clockSeconds == _lastClock && spread.IgnitedCells == _lastIgnited && fireSerial == _lastSerial) return;
            if (Time.realtimeSinceStartup - _lastUpdate < UpdatePeriodS) return;
            UpdateNow(registry, clockSeconds);
            _lastIgnited = spread.IgnitedCells;
            _lastSerial = fireSerial;
        }

        /// <summary>Updates the mask now, for the Arrival Time and a Sim Clock value.</summary>
        public void UpdateNow(TextureRegistry registry, double clockSeconds)
        {
            _lastClock = clockSeconds;
            _lastUpdate = Time.realtimeSinceStartup;
            if (GroupCount == 0) return;
            _cs.SetInt("_EnclosedGridSize", _cells);
            _cs.SetInt("_EnclosedGroupCount", GroupCount);
            _cs.SetFloat("_EnclosedClock", (float)clockSeconds);
            _cs.SetBuffer(_clear, "_EnclosedOpen", _open);
            _cs.Dispatch(_clear, (GroupCount + 1 + 63) / 64, 1, 1);
            int groupsXZ = (_cells + 7) / 8;
            _cs.SetBuffer(_mark, "_EnclosedOpen", _open);
            _cs.SetTexture(_mark, "_EnclosedGroups", _groups);
            _cs.SetTexture(_mark, "_Fuel", registry.Get(SimTextures.Fuel));
            _cs.SetTexture(_mark, "_ArrivalRead", registry.Get(SimTextures.ArrivalTime));
            _cs.Dispatch(_mark, groupsXZ, groupsXZ, 1);
            _cs.SetBuffer(_write, "_EnclosedOpen", _open);
            _cs.SetTexture(_write, "_EnclosedGroups", _groups);
            _cs.SetTexture(_write, "_EnclosedOut", _mask);
            _cs.Dispatch(_write, groupsXZ, groupsXZ, 1);
            Shader.SetGlobalTexture(EnclosedId, _mask);
        }

        public void Dispose()
        {
            Shader.SetGlobalTexture(EnclosedId, Texture2D.blackTexture);
            _open?.Release();
            if (_mask != null) { _mask.Release(); UnityEngine.Object.Destroy(_mask); }
            if (_groups != null) UnityEngine.Object.Destroy(_groups);
        }
    }
}
