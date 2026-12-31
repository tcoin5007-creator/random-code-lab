using PersonalOfficeSuite.Core;

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

var engines = EngineRegistry.GetAll();
var expectedIds = new HashSet<string>(
    ["word", "excel", "powerpoint", "outlook", "onenote", "access"],
    StringComparer.Ordinal);

Require(engines.Count == 6, "Exactly six core engines must be registered.");
Require(
    engines.Select(engine => engine.Id).Distinct(StringComparer.Ordinal).Count() == 6,
    "Engine IDs must be unique.");
Require(
    engines.Select(engine => engine.Id).ToHashSet(StringComparer.Ordinal).SetEquals(expectedIds),
    "The registry must contain the six approved engine IDs.");
Require(
    engines.All(engine => engine.LifecycleStatus == "planned"),
    "No engine may be marked implemented before its acceptance tests exist.");
Require(
    engines.All(engine => engine.ContractVersion == "0.1"),
    "All foundation engine descriptors must use contract version 0.1.");

Console.WriteLine("PASS: six engine descriptors, unique IDs and honest lifecycle states.");
