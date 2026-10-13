namespace Billable.Common.Domain;

/// <summary>
/// Base of every expected failure. Each failure is its own small record (for example
/// <c>InvoiceNotDraft</c>), and each operation lists exactly the failures it can produce in a
/// <c>union</c>. The compiler then forces every caller to handle every case.
/// <para>The base only carries what a ProblemDetails needs; it is not a catch-all to switch on.</para>
/// </summary>
public abstract record Error(string Code, string Message);

/// <summary>The "it worked, nothing to return" case of a union, e.g. <c>union ArchiveProjectResult(Success, ...)</c>.</summary>
public readonly record struct Success;
