using System;

namespace Mjolnir.SDK.Content;

/// <summary>
/// How far a mod item's box collider reaches past its model, along one of the collider's axes. The game's looks stand off
/// their colliders (a dropped rope's by 7.9 cm, a stick's by 3.6), because the ground is drawn above the terrain the physics
/// knows, a paved path more so: a model whose collider ends where it does sinks into the drawn ground. So the collider keeps,
/// on each side apart, the room its base's collider left round the base's look, and never less than
/// <see cref="MinimumRoom"/>: a base may leave none (the cured hide's collider ends at its look's bottom), and an item may come
/// to rest on any of its sides.
/// </summary>
internal static class ModelRest
{
    /// <summary>The least room, in metres, a fitted collider leaves past a model on every side.</summary>
    public const float MinimumRoom = 0.05f;

    /// <summary>
    /// The collider's span round a model spanning <paramref name="model"/>, given the base's collider span
    /// <paramref name="box"/> round the base's look <paramref name="look"/> (null when the base has none), all in the
    /// collider's own units, and the least room in those units.
    /// </summary>
    public static (float Minimum, float Maximum) Span((float Minimum, float Maximum) box, (float Minimum, float Maximum)? look,
        (float Minimum, float Maximum) model, float minimumRoom)
    {
        float below = look is { } l ? l.Minimum - box.Minimum : 0;
        float above = look is { } k ? box.Maximum - k.Maximum : 0;
        return (model.Minimum - Math.Max(below, minimumRoom), model.Maximum + Math.Max(above, minimumRoom));
    }
}
