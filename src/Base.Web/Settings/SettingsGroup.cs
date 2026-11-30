using System.Globalization;
using System.Text.Json;
using Base.Core;
using Base.Service;
using Base.Ui;
using Base.Web.Pages;

namespace Base.Web.Settings;

/// <summary>What kind of control a setting has in a <see cref="SettingsGroup"/>: a whole number in a range, an on-off switch, a short text, or one of a few words.</summary>
public enum SettingKind { Number, Switch, Text, Choice }

/// <summary>
/// One setting of a group, as the page shows it. The key is the key of a <see cref="SettingRule"/> the app declared (and its rule is what really decides what is stored: this only says how the field looks, OPS-03). <see cref="Default"/> is what the field
/// shows while nothing is stored (a number as text, <c>true</c> or <c>false</c> for a switch, a text, the value of a choice); saving an empty number or text takes the setting back to its default.
/// </summary>
public sealed record SettingField(string Key, SettingKind Kind, string LabelKey)
{
    public string? HintKey { get; init; }
    public string Default { get; init; } = "";

    /// <summary>The range of a number (the browser's hint; the rule of the setting is the check).</summary>
    public int Min { get; init; }
    public int Max { get; init; } = int.MaxValue;

    /// <summary>The longest text.</summary>
    public int MaxLength { get; init; } = 200;

    public Choice[] Choices { get; init; } = [];

    public static SettingField Number(string key, string labelKey, int min, int max, int @default, string? hintKey = null) =>
        new(key, SettingKind.Number, labelKey) { Min = min, Max = max, Default = @default.ToString(CultureInfo.InvariantCulture), HintKey = hintKey };

    public static SettingField Switch(string key, string labelKey, bool @default = false, string? hintKey = null) =>
        new(key, SettingKind.Switch, labelKey) { Default = @default ? "true" : "false", HintKey = hintKey };

    public static SettingField Text(string key, string labelKey, int maxLength = 200, string @default = "", string? hintKey = null) =>
        new(key, SettingKind.Text, labelKey) { MaxLength = maxLength, Default = @default, HintKey = hintKey };

    public static SettingField OneOf(string key, string labelKey, Choice[] choices, string @default, string? hintKey = null) =>
        new(key, SettingKind.Choice, labelKey) { Choices = choices, Default = @default, HintKey = hintKey };
}

/// <summary>
/// A group of the installation's settings as one card with one form (1.0 step 7d; the 42 settings of a real app are edited in groups): every field is drawn from its <see cref="SettingField"/>, with what is stored now (the JSON of
/// <c>ReadInstallationSettings</c>) or its default, and <see cref="Read"/> turns the posted form back into the changes the service <c>SaveInstallationSettings</c> takes, whose rules decide what is stored. The field names are the setting keys, so an error
/// the service names for a key stands at that key's field. The page owns the address, the permission and the redirect:
/// <code>[Page("/settings/proxy", BasePermissions.Settings)] ... Post: var (input, error) = SettingsGroup.Read(form, Fields); if (error is not null) return PageResult.Again(error); var r = await c.Run(save, input!); ...</code>
/// </summary>
/// <param name="titleKey">The heading of the card (a text key).</param>
/// <param name="fields">The fields, in the order shown.</param>
/// <param name="stored">The stored settings by key as JSON (what the read service gave); a key that is not there shows the default.</param>
/// <param name="state">The state of the form of the page (<c>Page.Form</c>): what was entered and what was wrong.</param>
/// <param name="action">Where the form posts.</param>
public sealed class SettingsGroup(string titleKey, IReadOnlyList<SettingField> fields, IReadOnlyDictionary<string, string> stored, FormState state, string action) : IComponent
{
    /// <summary>The key of a text for the button that saves; "Save" by default.</summary>
    public string SaveKey { get; init; } = "common.save";

    /// <summary>What a field shows when it is drawn: the stored value, else its default (the JSON of a text is decoded; anything unreadable falls back to the default).</summary>
    internal string Shown(SettingField field)
    {
        if (!stored.TryGetValue(field.Key, out var json)) return field.Default;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind switch
            {
                JsonValueKind.String => doc.RootElement.GetString() ?? field.Default,
                JsonValueKind.Number => doc.RootElement.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => field.Default,
            };
        }
        catch (JsonException) { return field.Default; }
    }

    public void Write(ref Html h)
    {
        var controls = new IComponent[fields.Count + 1];
        for (var i = 0; i < fields.Count; i++)
        {
            var f = fields[i];
            var shown = Shown(f);
            controls[i] = f.Kind switch
            {
                SettingKind.Switch => new FormSwitch(f.Key, f.LabelKey, state, shown == "true", f.HintKey),
                SettingKind.Choice => Hinted(new FormSelect(f.Key, f.LabelKey, state, f.Choices, shown) { Dropdown = f.Choices.Length > 4 }, f.HintKey),
                SettingKind.Number => Hinted(new FormControl(f.Key, f.LabelKey, state, ControlKind.Number, start: shown).Range(f.Min.ToString(CultureInfo.InvariantCulture), f.Max == int.MaxValue ? null : f.Max.ToString(CultureInfo.InvariantCulture)).Hints(inputmode: "numeric"), f.HintKey),
                _ => Hinted(new FormControl(f.Key, f.LabelKey, state, ControlKind.Text, f.MaxLength, shown), f.HintKey),
            };
        }
        controls[^1] = new El(Tag.Div, new Button(SaveKey)).Class("form-actions");
        new Card(titleKey, new ProblemNotice(state.Problem), new Form(action, controls)).Write(ref h);
    }

    private static FormControl Hinted(FormControl control, string? hintKey) => hintKey is null ? control : control.Hint(hintKey);

    private static FormSelect Hinted(FormSelect select, string? hintKey) => hintKey is null ? select : select.Hint(hintKey);

    /// <summary>
    /// The posted form as the changes the service takes: a switch is on when it was posted and off when it was not; a number or a text that is empty takes the setting back to its default; a number that is no whole number, or a choice that is not one of
    /// the options, stands at its field. The range of a number and the length of a text are the rule's check (the service answers an error for the key when it refuses). Returns the input, or the error to show again.
    /// </summary>
    public static (SaveSettingsInput? Input, Error? Error) Read(FormData form, IReadOnlyList<SettingField> fields)
    {
        var changes = new List<SettingChange>(fields.Count);
        var wrong = new Dictionary<string, string>();
        foreach (var f in fields)
        {
            var text = form.Get(f.Key).Trim();
            switch (f.Kind)
            {
                case SettingKind.Switch:
                    changes.Add(SettingChange.Flag(f.Key, text == "1"));
                    break;
                case SettingKind.Number:
                    if (text.Length == 0) changes.Add(SettingChange.Reset(f.Key));
                    else if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n)) wrong[f.Key] = Validator.NotValid;
                    else if (n < f.Min || n > f.Max) wrong[f.Key] = Validator.OutOfRange;
                    else changes.Add(new SettingChange(f.Key, n.ToString(CultureInfo.InvariantCulture)));
                    break;
                case SettingKind.Choice:
                    if (f.Choices.Any(c => c.Value == text)) changes.Add(SettingChange.Text(f.Key, text));
                    else wrong[f.Key] = Validator.NotValid;
                    break;
                default:
                    if (text.Length == 0) changes.Add(SettingChange.Reset(f.Key));
                    else if (text.Length > f.MaxLength) wrong[f.Key] = Validator.TooLong;
                    else changes.Add(SettingChange.Text(f.Key, text));
                    break;
            }
        }
        if (wrong.Count > 0) return (null, new Error(ErrorKind.Invalid, "invalid", "Please check the marked fields.", wrong));
        return (new SaveSettingsInput(changes), null);
    }
}
