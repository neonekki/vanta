namespace Vanta.Tweaks;

public sealed record TweakResult(string Section, string Label, string Detail, bool Ok);

public enum CardStatusKind { Unknown, NotApplied, Applied, Partial, NotInstalled, AppliedOutside, NeedsAdmin, Custom }

public sealed record CardStatus(string Text, CardStatusKind Kind);
