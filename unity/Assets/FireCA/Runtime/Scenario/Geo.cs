using System;

namespace FireCA
{
    /// <summary>
    /// The conversion between UTM coordinates and latitude and longitude (docs/decisions.md, decision D50). The
    /// equations are the series of Krueger to the third order of the third flattening, on the GRS 80 ellipsoid of
    /// NAD83. The error of the series is under 1 mm inside a UTM zone. WGS 84 differs from GRS 80 by under 1 mm.
    /// </summary>
    public static class Geo
    {
        const double A = 6378137.0;
        const double F = 1.0 / 298.257222101;
        const double K0 = 0.9996;
        const double FalseEasting = 500000.0;
        const double FalseNorthingSouth = 10000000.0;

        static readonly double N = F / (2.0 - F);
        static readonly double RectifyingRadius = A / (1.0 + N) * (1.0 + N * N / 4.0 + N * N * N * N / 64.0);

        /// <summary>The longitude of the central meridian of a UTM zone, degrees east.</summary>
        public static double CentralMeridianDeg(int zone) => zone * 6.0 - 183.0;

        /// <summary>Converts a UTM coordinate to latitude (degrees north) and longitude (degrees east).</summary>
        public static void UtmToLatLon(int zone, bool north, double eastingM, double northingM, out double latitudeDeg, out double longitudeDeg)
        {
            double n = N, n2 = n * n, n3 = n2 * n;
            double b1 = n / 2.0 - 2.0 * n2 / 3.0 + 37.0 * n3 / 96.0, b2 = n2 / 48.0 + n3 / 15.0, b3 = 17.0 * n3 / 480.0;
            double d1 = 2.0 * n - 2.0 * n2 / 3.0 - 2.0 * n3, d2 = 7.0 * n2 / 3.0 - 8.0 * n3 / 5.0, d3 = 56.0 * n3 / 15.0;
            double xi = (northingM - (north ? 0.0 : FalseNorthingSouth)) / (K0 * RectifyingRadius);
            double eta = (eastingM - FalseEasting) / (K0 * RectifyingRadius);
            double xi1 = xi - b1 * Math.Sin(2.0 * xi) * Math.Cosh(2.0 * eta) - b2 * Math.Sin(4.0 * xi) * Math.Cosh(4.0 * eta) - b3 * Math.Sin(6.0 * xi) * Math.Cosh(6.0 * eta);
            double eta1 = eta - b1 * Math.Cos(2.0 * xi) * Math.Sinh(2.0 * eta) - b2 * Math.Cos(4.0 * xi) * Math.Sinh(4.0 * eta) - b3 * Math.Cos(6.0 * xi) * Math.Sinh(6.0 * eta);
            double chi = Math.Asin(Math.Sin(xi1) / Math.Cosh(eta1));
            double phi = chi + d1 * Math.Sin(2.0 * chi) + d2 * Math.Sin(4.0 * chi) + d3 * Math.Sin(6.0 * chi);
            double lambda = Math.Atan2(Math.Sinh(eta1), Math.Cos(xi1));
            latitudeDeg = phi * 180.0 / Math.PI;
            longitudeDeg = CentralMeridianDeg(zone) + lambda * 180.0 / Math.PI;
        }

        /// <summary>Converts latitude (degrees north) and longitude (degrees east) to a UTM coordinate of a zone.</summary>
        public static void LatLonToUtm(int zone, bool north, double latitudeDeg, double longitudeDeg, out double eastingM, out double northingM)
        {
            double n = N, n2 = n * n, n3 = n2 * n;
            double a1 = n / 2.0 - 2.0 * n2 / 3.0 + 5.0 * n3 / 16.0, a2 = 13.0 * n2 / 48.0 - 3.0 * n3 / 5.0, a3 = 61.0 * n3 / 240.0;
            double phi = latitudeDeg * Math.PI / 180.0;
            double lambda = (longitudeDeg - CentralMeridianDeg(zone)) * Math.PI / 180.0;
            double c = 2.0 * Math.Sqrt(n) / (1.0 + n);
            double t = Math.Sinh(Atanh(Math.Sin(phi)) - c * Atanh(c * Math.Sin(phi)));
            double xi1 = Math.Atan2(t, Math.Cos(lambda));
            double eta1 = Atanh(Math.Sin(lambda) / Math.Sqrt(1.0 + t * t));
            double xi = xi1 + a1 * Math.Sin(2.0 * xi1) * Math.Cosh(2.0 * eta1) + a2 * Math.Sin(4.0 * xi1) * Math.Cosh(4.0 * eta1) + a3 * Math.Sin(6.0 * xi1) * Math.Cosh(6.0 * eta1);
            double eta = eta1 + a1 * Math.Cos(2.0 * xi1) * Math.Sinh(2.0 * eta1) + a2 * Math.Cos(4.0 * xi1) * Math.Sinh(4.0 * eta1) + a3 * Math.Cos(6.0 * xi1) * Math.Sinh(6.0 * eta1);
            eastingM = FalseEasting + K0 * RectifyingRadius * eta;
            northingM = (north ? 0.0 : FalseNorthingSouth) + K0 * RectifyingRadius * xi;
        }

        static double Atanh(double x) => 0.5 * Math.Log((1.0 + x) / (1.0 - x));

        /// <summary>A latitude and a longitude as text in decimal degrees, for example "39.57312 N   107.22650 W".</summary>
        public static string Format(double latitudeDeg, double longitudeDeg)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            return Math.Abs(latitudeDeg).ToString("F5", culture) + (latitudeDeg >= 0.0 ? " N   " : " S   ")
                + Math.Abs(longitudeDeg).ToString("F5", culture) + (longitudeDeg >= 0.0 ? " E" : " W");
        }
    }
}
