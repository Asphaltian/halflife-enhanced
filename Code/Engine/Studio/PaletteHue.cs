using System;

namespace GoldSrc.Studio;

public static class PaletteHue
{
	private const double HueScale = 360.0 / 255;

	public static void Replace( ref byte red, ref byte green, ref byte blue, int newHue )
	{
		var hue = (float)(newHue * HueScale);

		float r = red;
		float g = green;
		float b = blue;

		var maxColor = MathF.Max( MathF.Max( r, g ), b ) / 255f;
		var minColor = MathF.Min( MathF.Min( r, g ), b ) / 255f;

		var value = maxColor;
		var saturation = (maxColor - minColor) / maxColor;

		minColor = (1f - saturation) * value;

		var range = value - minColor;

		if ( hue <= 120f )
		{
			b = minColor;

			if ( hue < 60f )
			{
				r = value;
				g = (range * hue / (120f - hue)) + minColor;
			}
			else
			{
				g = value;
				r = ((120f - hue) * range / hue) + minColor;
			}
		}
		else if ( hue <= 240f )
		{
			r = minColor;

			if ( hue < 180f )
			{
				g = value;
				b = ((hue - 120f) * range / (240f - hue)) + minColor;
			}
			else
			{
				b = value;
				g = ((240f - hue) * range / (hue - 120f)) + minColor;
			}
		}
		else
		{
			g = minColor;

			if ( hue < 300f )
			{
				b = value;
				r = ((hue - 240f) * range / (360f - hue)) + minColor;
			}
			else
			{
				r = value;
				b = ((360f - hue) * range / (hue - 240f)) + minColor;
			}
		}

		red = (byte)(int)(r * 255f);
		green = (byte)(int)(g * 255f);
		blue = (byte)(int)(b * 255f);
	}
}
