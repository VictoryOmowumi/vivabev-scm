namespace VivaBev.SharedKernel.Domain;

/// <summary>
/// Keeps a field-by-field history of this aggregate: who changed what, from what to what, and when. Changes to its
/// parts (lines, contacts, commitments) are recorded under it too.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class AuditedAttribute : Attribute;

/// <summary>Leaves this property out of the audit history (a large text blob, a derived figure, a secret).</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class NotAuditedAttribute : Attribute;
