namespace VivaBev.SharedKernel.Errors;

/// <summary>Someone else is changing the same thing right now; trying again in a moment should work.</summary>
public sealed class ConflictException(string message) : Exception(message);
