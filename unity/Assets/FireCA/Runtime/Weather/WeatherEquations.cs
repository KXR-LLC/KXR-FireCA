using System;

namespace FireCA
{
    /// <summary>
    /// The weather equations of docs/03-weather-wind.md on the CPU. Weather.hlsl holds the same equations for the GPU.
    /// The class has no Unity dependency.
    /// </summary>
    public static class WeatherEquations
    {
        public const double SolarConstantWm2 = 1361.0;
        public const double Tau1hS = 3600.0;
        public const double Tau10hS = 36000.0;
        public const double Tau100hS = 360000.0;
        public const double MinMoisture1h = 0.01;
        public const double MaxMoisture1h = 0.35;
        /// <summary>The fuel moisture equations use a midflame wind of 0.4 times the Surface Wind speed.</summary>
        public const double MoistureWindFactor = 0.4;

        /// <summary>Local solar time, hours from 0 to 24.</summary>
        public static double SolarHour(double startSolarHour, double simClockS)
        {
            double h = (startSolarHour + simClockS / 3600.0) % 24.0;
            return h < 0.0 ? h + 24.0 : h;
        }

        /// <summary>Air temperature at referenceElevationM, deg C. The temperature peaks at 15:00 solar time.</summary>
        public static double ReferenceTempC(double tempMaxC, double tempMinC, double solarHour)
        {
            double mean = 0.5 * (tempMaxC + tempMinC), amp = 0.5 * (tempMaxC - tempMinC);
            return mean + amp * Math.Cos(2.0 * Math.PI * (solarHour - 15.0) / 24.0);
        }

        /// <summary>The observed air temperature (deg C) and humidity (percent) at a time, by linear interpolation. The ends hold their values.</summary>
        public static void InterpolateObservations(ScenarioData.WeatherObservation[] observations, double hours, out double tempC, out double rhPct)
        {
            int n = observations.Length;
            if (hours <= observations[0].hour) { tempC = observations[0].tempC; rhPct = observations[0].rhPct; return; }
            for (int i = 1; i < n; i++)
            {
                if (hours > observations[i].hour) continue;
                double w = (hours - observations[i - 1].hour) / Math.Max(observations[i].hour - observations[i - 1].hour, 1e-9);
                tempC = observations[i - 1].tempC + (observations[i].tempC - observations[i - 1].tempC) * w;
                rhPct = observations[i - 1].rhPct + (observations[i].rhPct - observations[i - 1].rhPct) * w;
                return;
            }
            tempC = observations[n - 1].tempC;
            rhPct = observations[n - 1].rhPct;
        }

        /// <summary>
        /// The tempMaxC, tempMinC, and rhMinPct that make ReferenceTempC and RelativeHumidityPct give an observed
        /// temperature and an observed humidity at a solar hour.
        /// </summary>
        public static void DiurnalValuesFor(double tempC, double rhPct, double solarHour, out double tempMaxC, out double tempMinC, out double rhMinPct)
        {
            const double amp = 0.25;
            double mean = tempC - amp * Math.Cos(2.0 * Math.PI * (solarHour - 15.0) / 24.0);
            tempMaxC = mean + amp;
            tempMinC = mean - amp;
            rhMinPct = rhPct * SaturationVaporPressure(tempC) / SaturationVaporPressure(tempMaxC);
        }

        public static double AirTempC(double referenceTempC, double lapseRateCPerKm, double elevationM, double referenceElevationM) =>
            referenceTempC - lapseRateCPerKm * (elevationM - referenceElevationM) / 1000.0;

        /// <summary>Saturation vapor pressure, hPa. T in deg C.</summary>
        public static double SaturationVaporPressure(double tC) => 6.112 * Math.Exp(17.67 * tC / (tC + 243.5));

        public static double VaporPressure(double rhMinPct, double tempMaxC) => rhMinPct / 100.0 * SaturationVaporPressure(tempMaxC);

        public static double RelativeHumidityPct(double vaporPressureHPa, double airTempC) =>
            Math.Min(100.0, Math.Max(1.0, 100.0 * vaporPressureHPa / SaturationVaporPressure(airTempC)));

        /// <summary>The sun direction, a unit vector in world axes (X east, Y up, Z north).</summary>
        public static void SunDirection(double latitudeDeg, int dayOfYear, double solarHour, out double x, out double y, out double z)
        {
            const double deg = Math.PI / 180.0;
            double decl = 23.44 * deg * Math.Sin(2.0 * Math.PI * (284 + dayOfYear) / 365.0);
            double hourAngle = 15.0 * deg * (solarHour - 12.0);
            double lat = latitudeDeg * deg;
            y = Math.Sin(lat) * Math.Sin(decl) + Math.Cos(lat) * Math.Cos(decl) * Math.Cos(hourAngle);
            x = -Math.Cos(decl) * Math.Sin(hourAngle);
            z = Math.Cos(lat) * Math.Sin(decl) - Math.Sin(lat) * Math.Cos(decl) * Math.Cos(hourAngle);
        }

        /// <summary>The sun elevation above the horizon, degrees.</summary>
        public static double SunElevationDeg(double latitudeDeg, int dayOfYear, double solarHour)
        {
            SunDirection(latitudeDeg, dayOfYear, solarHour, out _, out double y, out _);
            return Math.Asin(Math.Min(1.0, Math.Max(-1.0, y))) * 180.0 / Math.PI;
        }

        /// <summary>Direct normal irradiance, W/m2. sunY is the sine of the sun elevation.</summary>
        public static double DirectNormalIrradiance(double sunY) =>
            sunY > 0.02 ? SolarConstantWm2 * Math.Pow(0.75, 1.0 / sunY) : 0.0;

        // ---- the light of the display (docs/decisions.md, decision D42). The simulation does not read these values. ----

        /// <summary>The lowest sine of the elevation of the directional light. Below it, the light keeps this elevation and fades.</summary>
        public const double MinLightSunY = 0.06;
        /// <summary>The sine of the sun elevation at which the night starts: the light of the sun is 0 at this value and below.</summary>
        public const double NightSunY = -0.10;
        /// <summary>The count of decades by which the light falls through the twilight.</summary>
        public const double TwilightDecades = 4.0;

        /// <summary>
        /// The share of the light of the sun and the day sky that is left, from 1 with the sun at MinLightSunY or
        /// above, to 0 at NightSunY. The fall is exponential, so the auto exposure of the camera follows it at an
        /// even rate. sunY is the sine of the sun elevation.
        /// </summary>
        public static double TwilightFactor(double sunY)
        {
            if (sunY >= MinLightSunY) return 1.0;
            if (sunY <= NightSunY) return 0.0;
            double u = (MinLightSunY - sunY) / (MinLightSunY - NightSunY);
            // The last part goes to exactly 0 with no step.
            double e = Math.Min(1.0, (1.0 - u) / 0.15);
            double end = e * e * (3.0 - 2.0 * e);
            return Math.Pow(10.0, -TwilightDecades * u) * end;
        }

        /// <summary>The optical depth of the air at the zenith for red, green, and blue light, for the Plants and the smoke.</summary>
        public const double TauRed = 0.10, TauGreen = 0.16, TauBlue = 0.30;

        /// <summary>
        /// The share of the direct light of the sun that reaches the ground, for one optical depth. The path
        /// through the air is 1 / sunY, and the sun elevation does not go below MinLightSunY.
        /// </summary>
        public static double SunTransmittance(double sunY, double tau) => Math.Exp(-tau / Math.Max(sunY, MinLightSunY));

        /// <summary>The share of the luminance of the day sky at a sun elevation, from 0 to 1.</summary>
        public static double DaySkyShare(double sunY)
        {
            double day = Math.Min(1.0, Math.Max(sunY, MinLightSunY) * 4.0);
            return day * day;
        }

        /// <summary>Equilibrium moisture content, percent. H is relative humidity (percent). T is temperature (deg F).</summary>
        public static double EmcPct(double h, double t)
        {
            if (h < 10.0) return 0.03229 + 0.281073 * h - 0.000578 * h * t;
            if (h < 50.0) return 2.22749 + 0.160107 * h - 0.014784 * t;
            return 21.0606 + 0.005565 * h * h - 0.00035 * h * t - 0.483199 * h;
        }

        /// <summary>Equilibrium moisture content of the 1-hour fuel at the fuel surface, fraction.</summary>
        public static double FuelLevelEmc(double airTempC, double rhPct, double insolationWm2, double midflameMps)
        {
            double taF = airTempC * 9.0 / 5.0 + 32.0;
            double iCal = insolationWm2 / 697.8;
            double uMph = midflameMps * 2.23694;
            double tfF = taF + iCal / (0.015 * uMph + 0.026);
            double rhF = rhPct * Math.Exp(-0.033 * (tfF - taF));
            return EmcPct(rhF, tfF) / 100.0;
        }

        /// <summary>Moves a moisture value toward the equilibrium value over a time step.</summary>
        public static double Relax(double moisture, double emc, double dtS, double tauS) =>
            moisture + (emc - moisture) * (1.0 - Math.Exp(-dtS / tauS));
    }
}
