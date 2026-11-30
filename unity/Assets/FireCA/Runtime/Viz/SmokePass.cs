using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FireCA
{
    /// <summary>
    /// The Smoke Pass: the HDRP Custom Pass that draws the smoke volume (docs/04-visualization.md).
    /// The pass draws a full-screen ray march through the Smoke texture of the Wind Grid, over the camera color.
    /// </summary>
    [Serializable]
    public sealed class SmokePass : CustomPass
    {
        static readonly int SmokeParamsId = Shader.PropertyToID("_FireCA_SmokeParams");
        static readonly int SunDirectionId = Shader.PropertyToID("_FireCA_SunDirection");
        static readonly int SunColorId = Shader.PropertyToID("_FireCA_SunColor");
        static readonly int SkyColorId = Shader.PropertyToID("_FireCA_SkyColor");

        /// <summary>The ambient luminance on the smoke at night, in nits.</summary>
        public static Color NightSkyColor => WeatherModel.NightSkyColor;

        // Unity does not allow the creation of a keyword while it loads the pass, so the first Execute creates it.
        GlobalKeyword _windNestKeyword;
        bool _hasKeyword;

        /// <summary>The material of FireCA/SmokePass.</summary>
        public Material material;

        protected override void Execute(CustomPassContext ctx)
        {
            FireCAApp app = FireCAApp.Instance;
            if (material == null || app == null || app.Scenario == null || app.Wind == null || !app.Wind.Enabled) return;
            if (!app.SmokeVisible || app.SmokeDensity <= 0f) return;

            WeatherModel weather = app.Weather;
            // The Weather Model gives the light of the sun on the ground and the ambient light of the sky, with one
            // rule for the terrain, the Plants, and the smoke (docs/decisions.md, decisions D30 and D42). The night
            // value must stay near the light on the terrain, or the auto exposure of the camera makes the smoke glow.
            Vector3 sun = weather.LightSunDirection;
            Color sunColor = weather.GroundSunColor;
            Color sky = weather.AmbientSkyColor;

            ctx.propertyBlock.SetVector(SmokeParamsId, new Vector4(app.SmokeDensity, Mathf.Clamp01(app.SmokeDarkness), Mathf.Clamp01(app.SmokeBillows), app.TurbulenceGain));
            ctx.propertyBlock.SetVector(SunDirectionId, new Vector4(sun.x, sun.y, sun.z, 0f));
            ctx.propertyBlock.SetVector(SunColorId, sunColor);
            ctx.propertyBlock.SetVector(SkyColorId, sky);
            // The shader has one variant with the Wind Nest and one with no Wind Nest (decision D32).
            if (!_hasKeyword)
            {
                _windNestKeyword = GlobalKeyword.Create("FIRECA_WIND_NEST");
                _hasKeyword = true;
            }
            ctx.cmd.SetKeyword(_windNestKeyword, app.Nest != null && app.Nest.Active);
            CoreUtils.DrawFullScreen(ctx.cmd, material, ctx.propertyBlock, shaderPassId: 0);
        }
    }
}
