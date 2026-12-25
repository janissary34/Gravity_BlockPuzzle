#if UNITY_EDITOR
using UnityEngine;

namespace GravityPuzzle.Editor
{
    /// <summary>
    /// Maps a piece colour to the shared material palette. The level editor
    /// uses it to suggest a palette ID; runtime consumes the authored ID only.
    /// </summary>
    public static class PiecePaletteMigration
    {
        public static string ResolvePaletteId(Color source)
        {
            Color.RGBToHSV(source, out float hue, out float saturation, out float value);
            if (value < .18f || (value < .28f && saturation < .25f))
                return "Black";

            if (saturation < .12f)
                return value < .5f ? "Black" : "White";

            // Legacy levels use lightened source tints, while the final
            // materials are deeply saturated. Map by the deliberately
            // authored hue bands rather than nearest RGB distance, which
            // incorrectly turns legacy red pieces orange.
            if (hue < .045f)
                return source.g < .4f ? "Red" : "Orange";
            else if (hue < .16f)
                return "Orange";
            else if (hue < .26f)
                return "Yellow";
            else if (hue < .45f)
                return "GreenLight";
            else if (hue < .63f)
                return "BlueLight";
            else if (hue < .84f)
                return "Purple";
            else
                return "Pink";
        }
    }
}
#endif
