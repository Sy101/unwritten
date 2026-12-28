namespace Unwritten;

public class Attitude : IExposable
{
    public const int MostAtOnce = 25;
    private const int Most = 100, FadesPerDay = 2, Noticed = 10, Strong = 50;

    public string teller = ""; // A name, because the mod that brought the storyteller may be gone.
    internal float value;
    internal string why = "";
    internal int tick;

    private float Value => Math.Sign(value) * Math.Max(0, Math.Abs(value) - FadesPerDay * (Now - tick) / (float)GenDate.TicksPerDay);

    private int Level => Value switch { >= Strong => 2, >= Noticed => 1, > -Noticed => 0, > -Strong => -1, _ => -2 };

    public Phrase Line => Level == 0 ? null : new("Unwritten.Attitude." + Level switch { 2 => "Devoted", 1 => "Fond", -1 => "Grudge", _ => "Bitter" }, Prayers.Name, why);

    public string ForAi => Math.Round(Value) is var now && now == 0 ? null : $"{now:+0;-0}. What you remember: {why}";

    // What the player is told, or null if they would not notice.
    public Phrase Move(float change, string because)
    {
        int before = Level;
        (value, why, tick) = (Math.Clamp(Value + change, -Most, Most), because, Now);
        return Level == before ? null : Line ?? new(before < 0 ? "Unwritten.Attitude.Forgiven" : "Unwritten.Attitude.Cooled", Prayers.Name, why);
    }

    public void ExposeData()
    {
        Scribe_Values.Look(ref teller, "teller", "");
        Scribe_Values.Look(ref value, "value");
        Scribe_Values.Look(ref why, "why", "");
        Scribe_Values.Look(ref tick, "tick");
    }
}
