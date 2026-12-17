namespace Base.Ui;

/// <summary>SPIKE: a pattern whose actions belong in the top bar of the shell (UI-30, UI-26). A page hands <see cref="Bar"/> to <c>PageBody.Add</c> and sets <see cref="BarMoved"/>, so the pattern does not write it in place a second time.</summary>
public interface IPatternBar
{
    ActionBar Bar { get; }
    bool BarMoved { set; }
}
