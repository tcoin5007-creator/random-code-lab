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
    engines.Single(engine => engine.Id == "word").LifecycleStatus == "partial",
    "Word Engine must report its implemented DOCX slice without claiming full parity.");
Require(
    engines.Single(engine => engine.Id == "excel").LifecycleStatus == "partial",
    "Excel Engine must report only its verified XLSX package slice.");
Require(
    engines.Single(engine => engine.Id == "powerpoint").LifecycleStatus == "partial",
    "PowerPoint Engine must report its tested native PPTX slice without claiming full parity.");
Require(
    engines.Single(engine => engine.Id == "outlook").LifecycleStatus == "partial",
    "Outlook Engine must report its bounded MIME EML slice without claiming mailbox/provider parity.");
Require(
    engines.Single(engine => engine.Id == "access").LifecycleStatus == "partial",
    "Access Engine must report its native .posdb relational slice without claiming .accdb compatibility.");
Require(
    engines.Single(engine => engine.Id == "onenote").LifecycleStatus == "partial",
    "OneNote Engine must report its native .posnote notebook slice without claiming .one/.onepkg compatibility.");
    "Product engines without an implemented slice must remain planned.");
Require(
    engines.All(engine => engine.ContractVersion == "0.1"),
    "All foundation engine descriptors must use contract version 0.1.");

Console.WriteLine("PASS: six engine descriptors, unique IDs and honest lifecycle states.");
