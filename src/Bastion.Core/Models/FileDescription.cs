namespace Bastion.Core.Models;

/// <summary>
/// A program file's version resource: its description and the company that made it.
/// </summary>
public sealed record FileDescription(string? Description, string? CompanyName);
