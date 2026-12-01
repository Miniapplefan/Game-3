using UnityEngine;

namespace Game3.ProceduralEnvironment
{
	internal static class ProceduralDebugPalette
	{
		private static readonly float[] RoomValues = { 0.46f, 0.62f, 0.78f, 0.96f };

		public static Color GetClusterColor(int clusterId)
		{
			const float GoldenRatioConjugate = 0.61803398875f;
			const float MaximumClusterHue = 0.80f;
			float distributedHue = Mathf.Repeat(0.08f + clusterId * GoldenRatioConjugate, 1f);
			float hueWithoutPink = distributedHue * MaximumClusterHue;
			return Color.HSVToRGB(hueWithoutPink, 0.72f, 0.88f);
		}

		public static Color GetRoomColor(int clusterId, int shadeIndex)
		{
			Color baseColor = GetClusterColor(clusterId);
			Color.RGBToHSV(baseColor, out float hue, out float saturation, out _);
			int safeShadeIndex = Mathf.Clamp(shadeIndex, 0, RoomValues.Length - 1);
			return Color.HSVToRGB(hue, saturation, RoomValues[safeShadeIndex]);
		}
	}
}
