namespace PersonalOfficeSuite.Core;

/// <summary>
/// Describes a product engine and its current implementation lifecycle.
/// The descriptor is metadata only; it does not imply feature completeness.
/// </summary>
public sealed record EngineDescriptor(
    string Id,
    string DisplayName,
    string LifecycleStatus,
    string ContractVersion,
    string Description);
