using Base.Core;

namespace Base.Service;

/// <summary>
/// What a job never runs (decision 624, SVC-02, SEC-03): a job has no person at the screen, so a step that needs the person's own hand is closed to it, fail closed. The one list, used by <see cref="SystemCalls"/> for every service it runs and by
/// <see cref="RequestScope.Run{TIn, TOut}"/> for a caller that came as <see cref="Via.Job"/>: a service that is <see cref="Danger.Dangerous"/> or <see cref="Danger.Critical"/>, one with a step-up, one that spends a proof, one that shows or handles a secret,
/// one that cannot be undone, one that deletes for the archive (<see cref="ServiceInfo.Restore"/>), and every service of the accounts (the never-list of the tool door, TOOL-04). The refusal says nothing of which of these it was.
/// </summary>
public static class JobRule
{
    /// <summary>The error a refused call returns; one code for every reason.</summary>
    public static Error Refused { get; } = Error.Forbidden("job.refused", "A job does not run this service.");

    /// <summary>Why a job may never run this service, or null when it may.</summary>
    public static string? RefusedBecause(Type service, ServiceInfo info)
    {
        if (info.Danger is Danger.Dangerous or Danger.Critical) return $"its danger is {info.Danger}";
        if (info.StepUp is not null) return "it has a step-up";
        if (info.SpendsProof) return "it spends a proof";
        if (info.Secret) return "it is marked secret";
        if (info.NoUndo) return "it cannot be undone";
        if (info.Restore is not null) return "it deletes into the archive";
        if (service.Assembly.GetName().Name == "Base.Accounts") return "it is a service of the accounts";
        return null;
    }
}
