namespace GitManager.Core;

/// <summary>
/// One Git identity: the name and email that end up in user.name / user.email.
/// No passwords or tokens, ever. The Id lets us find the account again after
/// its name or email has been edited.
/// </summary>
public record Account(Guid Id, string Name, string Email);
