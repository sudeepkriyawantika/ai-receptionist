using System.Text.RegularExpressions;

namespace Receptionist.Portal.Forms;

// Turns a business name into a stable, readable, UNIQUE handle. Pure by design: the caller passes
// the "is this id already taken?" test in as a delegate, so this is unit-testable with no database.
public static class TenantIdFactory
{
    private const int MaxLength = 31;    // same ceiling the old hand-typed rule enforced
    private const string Fallback = "tenant";

    public static string Create(string businessName, Func<string, bool> isTaken)
    {
        var baseSlug = Slugify(businessName);

        // Shortest unique form first: the bare slug, then slug-2, slug-3, …
        if (!isTaken(baseSlug))
            return baseSlug;

        for (var n = 2; ; n++)
        {
            var suffix = "-" + n;                       // "-2", … "-10", …
            var room = MaxLength - suffix.Length;       // reserve space for the suffix
            var head = (baseSlug.Length <= room ? baseSlug : baseSlug[..room]).TrimEnd('-');
            var candidate = head + suffix;
            if (!isTaken(candidate))
                return candidate;
        }
    }

    private static string Slugify(string name)
    {
        // Apostrophes vanish rather than split a word: "Joe's" -> "joes", not "joe-s".
        var cleaned = name.ToLowerInvariant().Replace("'", "").Replace("\u2019", "");

        // Every run of non-[a-z0-9] collapses to a single '-'; trim stray hyphens off the ends.
        var slug = Regex.Replace(cleaned, "[^a-z0-9]+", "-").Trim('-');

        if (slug.Length == 0)
            slug = Fallback;                            // name was all punctuation / non-ASCII

        if (slug.Length > MaxLength)
            slug = slug[..MaxLength].TrimEnd('-');      // cap, and never end on a dangling '-'

        return slug;
    }
}