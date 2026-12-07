namespace Base.Ui;

/// <summary>How round the corners are: cards 8, 14 or 24 (COLOR-01).</summary>
public enum Radius { Square, Soft, Round }

/// <summary>How much room rows, cards and controls take (COLOR-01). A person may choose their own density (the setting <c>density</c>).</summary>
public enum Density { Compact, Normal, Airy }

/// <summary>How deep the shadows are (COLOR-01): none (no shadow at all), soft, strong.</summary>
public enum Elevation { None, Soft, Strong }

/// <summary>The bundled font of the app (COLOR-01): Inter Tight, Manrope or IBM Plex Sans, all served by the app itself.</summary>
public enum Font { InterTight, Manrope, Plex }

/// <summary>
/// The look of an app apart from its colour (COLOR-01, decision 385): four named steps, set once in <c>BaseAppOptions.Look</c> and written by the server as attributes on <c>&lt;html&gt;</c> (<c>data-radius</c>,
/// <c>data-density</c>, <c>data-elevation</c>, <c>data-font</c>) on every page, like <c>data-scheme</c>. <c>Kit/tokens.css</c> maps each value to the tokens. <see cref="Default"/> is the look of
/// base 1.x ("Airy"), so an app that sets none looks as before.
/// </summary>
public sealed record Look(Radius Radius, Density Density, Elevation Elevation, Font Font)
{
    public static Look Default { get; } = new(Radius.Round, Density.Airy, Elevation.Soft, Font.InterTight);

    /// <summary>The value as it stands in the attribute and in tokens.css: lower case, words joined by a hyphen (<c>InterTight</c> is <c>inter-tight</c>).</summary>
    public static string Word(Enum value) => string.Concat(value.ToString().Select((c, i) => char.IsUpper(c) ? (i == 0 ? "" : "-") + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>The words a person may choose for their density, and the one that leaves it to the app.</summary>
    public const string AppDensity = "app";

    /// <summary>The density to write: the person's own choice when it is one of the three, else the app's (<see cref="AppDensity"/> and no choice both leave it to the app).</summary>
    public string DensityFor(string? person) => Enum.GetValues<Density>().Select(d => Word(d)).Contains(person ?? "") ? person! : Word(Density);
}
