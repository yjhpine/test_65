namespace ActionPlatformer.Units.Features
{
    // Something a jam shot can hit: it loses teleporting for a while and nothing else (spec 2026-11-30 ch.3).
    public interface IGlitchJammable
    {
        // A longer lock already running is never shortened.
        void Jam(float seconds);
        bool IsJammed { get; }
    }
}
