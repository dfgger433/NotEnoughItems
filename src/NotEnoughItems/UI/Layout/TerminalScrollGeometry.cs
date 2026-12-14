using UnityEngine;

namespace NotEnoughItems;

/// <summary>Geometry and value mapping for the fixed-height terminal-style scrollbar.</summary>
internal readonly struct TerminalScrollGeometry
{
    internal const float LaneWidth = 18f, TrackWidth = 6f, HitWidth = 12f, ThumbWidth = 12f, ThumbHeight = 15f;

    internal readonly Rect Track, Hit;
    internal readonly float MaxScroll, Scale, FixedThumbHeight;

    internal bool Enabled => MaxScroll > 0f;

    internal TerminalScrollGeometry(Rect viewport, float contentHeight, float scale = 1f)
    {
        Scale = Mathf.Max(.01f, scale);
        float trackWidth = TrackWidth * Scale;
        float hitWidth = HitWidth * Scale;
        Track = new Rect(viewport.xMax - 12f * Scale, viewport.y, trackWidth, Mathf.Max(0f, viewport.height));
        Hit = new Rect(Track.center.x - hitWidth * .5f, Track.y, hitWidth, Track.height);
        MaxScroll = Mathf.Max(0f, contentHeight - viewport.height);
        FixedThumbHeight = Mathf.Min(ThumbHeight * Scale, Track.height);
    }

    internal float Clamp(float scroll) => Mathf.Clamp(scroll, 0f, MaxScroll);

    internal Rect Thumb(float scroll)
    {
        float travel = Mathf.Max(0f, Track.height - FixedThumbHeight);
        float position = MaxScroll <= 0f ? 0f : travel * Clamp(scroll) / MaxScroll;
        return new Rect(Track.center.x - ThumbWidth * Scale * .5f,
            Track.y + position, ThumbWidth * Scale, FixedThumbHeight);
    }

    internal float ScrollAt(float thumbTop)
    {
        float travel = Track.height - FixedThumbHeight;
        if (MaxScroll <= 0f || travel <= 0f) return 0f;
        return MaxScroll * Mathf.Clamp01((thumbTop - Track.y) / travel);
    }

    internal float Wheel(float scroll, float delta, float step)
    {
        if (!Enabled || delta == 0f) return Clamp(scroll);
        return Clamp(Clamp(scroll) + Mathf.Sign(delta) * Mathf.Max(1f, step));
    }
}
