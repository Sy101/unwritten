using System;
using System.Globalization;
using Verse;
using static Unwritten.Phrase;

namespace Unwritten;

public sealed class Spent : IExposable
{
    private long since = DateTime.Now.Ticks;
    private double dollars;
    private long read, written, unpriced;

    public void Add(Used used)
    {
        read += used.Read;
        written += used.Written;
        if (used.Dollars is { } more) dollars += more;
        else unpriced += used.Read + used.Written;
    }

    public Phrase Text
    {
        get
        {
            string tokens = Number(read + written);
            if (unpriced == read + written) return new("Unwritten.Spent.NoPrice", tokens);
            Phrase cost = dollars is > 0 and < 0.01 ? new("Unwritten.Spent.Little", tokens) : new("Unwritten.Spent", tokens, dollars.ToString("N2", CultureInfo.InvariantCulture));
            return unpriced > 0 ? new("Unwritten.NextSentence", cost, new Phrase("Unwritten.Spent.PartlyNoPrice", Number(unpriced))) : cost;
        }
    }

    public string Details(Service service) =>
        Say("Unwritten.SpentDetails", service.Name, new DateTime(since).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Number(read), Number(written)) + "\n\n"
        + (unpriced == read + written ? Say("Unwritten.SpentGaps") : Say("Unwritten.NextSentence",
            service.Program != null || service.Id == "openrouter" ? new Phrase("Unwritten.PricesFromService", service.Name) : new Phrase("Unwritten.PricesFromWebsite", service.Name, Costs.PricesOf), new Phrase("Unwritten.SpentGaps")));

    private static string Number(long tokens) => tokens.ToString("N0", CultureInfo.InvariantCulture);

    public void ExposeData()
    {
        Scribe_Values.Look(ref since, "since");
        Scribe_Values.Look(ref dollars, "dollars");
        Scribe_Values.Look(ref read, "read");
        Scribe_Values.Look(ref written, "written");
        Scribe_Values.Look(ref unpriced, "unpriced");
    }
}
