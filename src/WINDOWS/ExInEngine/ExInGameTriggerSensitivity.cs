namespace NOVORA.ExInEngine;

/// <summary>
/// Sensibilidad personalizada de los gatillos (LT/RT) en modo juego y calibración aplicada.
/// 100 % equivale al recorrido lineal calibrado; valores &gt; 100 % crean respuesta rápida (hair-trigger)
/// y valores &lt; 100 % suavizan el recorrido.
/// </summary>
internal static class ExInGameTriggerSensitivity
{
    internal const double MinimumVE = 0.25;
    internal const double MaximumVE = 2.00;
    internal const double DefaultVE = 1.00;

    internal static void ValidateVE(double value)
    {
        if (!double.IsFinite(value) || value is < MinimumVE or > MaximumVE)
            throw new ArgumentOutOfRangeException(nameof(value),
                $"La sensibilidad de gatillos debe estar entre {MinimumVE:0.##} y {MaximumVE:0.##}.");
    }

    internal static ExInState ScaleVE(ExInState state, double sensitivity)
    {
        if (Math.Abs(sensitivity - DefaultVE) < 0.0001) return state;

        return state with
        {
            LeftTrigger = ScaleTriggerVE(state.LeftTrigger, sensitivity),
            RightTrigger = ScaleTriggerVE(state.RightTrigger, sensitivity)
        };
    }

    private static short ScaleTriggerVE(short value, double sensitivity) =>
        (short)Math.Clamp((int)Math.Round(Math.Max(0, (int)value) * sensitivity), 0, short.MaxValue);
}
