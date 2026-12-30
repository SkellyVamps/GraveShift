// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared.Body.Components;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// What every reagent does to a body, compared with the files in the folder "Recorded".
/// To write the files again after a wanted change, set the environment variable GRAVESHIFT_REWRITE_RECORDED_DATA to 1
/// (see <see cref="RecordedData.RewriteVariable"/>), run these tests, and read the difference before keeping it.
/// </summary>
/// <remarks>
/// Every reagent gets bodies of its own, which stand far apart on one map with good air. The files hold the difference to a body
/// in the same state that got nothing, so hunger, bleeding and pain by themselves don't count. An effect that comes only with a
/// certain chance always comes here: a recorded number must not depend on luck.
/// </remarks>
[TestOf(typeof(MetabolizerSystem))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
public sealed class MedicineTest : GameTest
{
    // Chances are changed in memory, so nobody else may get this server.
    public override PoolSettings PoolSettings => new() { Connected = false, Destructive = true };

    private const string ReagentsFile = "medicine-human.txt";
    private const string SpeciesFile = "medicine-species.txt";
    private const string CyberneticsFile = "medicine-cybernetics.txt";
    private const string SpecialFile = "medicine-special.txt";
    private const string OrgansFile = "metabolizers.txt";

    /// <summary>
    /// Organs work once a second. The half second keeps away from the moment when they do.
    /// </summary>
    private const float Seconds = 5.5f;

    // Some wounds have dripped once more than others by the time of the measurement.
    private const string Blood = "BloodPercent";
    private const double BloodTolerance = 2;

    private const int Seed = 1234;

    /// <summary>
    /// How many times everything is done to write a file.
    /// </summary>
    private const int Repeats = 5;

    private static readonly EntProtoId Human = "MobHuman";
    private static readonly ProtoId<MetabolismGroupPrototype> Gas = "Gas";
    private static readonly ProtoId<SpeciesPrototype> HumanSpecies = "Human";
    private static readonly ProtoId<SpeciesPrototype> Cyborg = "Cyborg";
    private static readonly ProtoId<SpeciesPrototype> Shadowling = "Shadowling";

    // The name of a patient, its damage of each type on the whole body, and how much it gets.
    private static readonly (string Name, float Damage, float Amount)[] Patients =
    [
        ("healthy", 0f, 50f),
        ("hurt", 6f, 10f),
        ("dying", 18f, 10f),
    ];

    /// <summary>
    /// Reagents that treat some species differently.
    /// </summary>
    private static readonly ProtoId<ReagentPrototype>[] SpeciesReagents =
    [
        "Allicin", "Bicaridine", "Blood", "Ethanol", "Iron", "Milk", "Morphine", "Nanites", "Potash", "RobustHarvest", "Saline",
        "Theobromine", "UncookedAnimalProteins", "WeldingFuel",
    ];

    private static readonly ProtoId<ReagentPrototype>[] SpeciesGases = ["Ammonia", "CarbonDioxide", "Nitrogen", "Oxygen", "Plasma", "Water"];

    private static readonly EntProtoId[] CyberneticHearts = ["BasicCyberneticHeart", "UpgradedCyberneticHeart"];
    private static readonly EntProtoId[] CyberneticLivers = ["BasicCyberneticLiver"];
    private static readonly EntProtoId[] CyberneticLungs = ["BasicCyberneticLungs", "UpgradedCyberneticLungs"];

    private static readonly ProtoId<ReagentPrototype>[] CyberneticReagents = ["Bicaridine", "Dylovene", "Epinephrine", "Ethanol", "SpaceDrugs", "Toxin"];

    private static readonly (string Name, Type Organ)[] Organs =
    [
        ("heart", typeof(HeartComponent)),
        ("liver", typeof(LiverComponent)),
        ("lungs", typeof(LungComponent)),
        ("stomach", typeof(StomachComponent)),
    ];

    // One for each organ: heart, liver and stomach.
    private static readonly ProtoId<ReagentPrototype>[] OrganReagents = ["Bicaridine", "Ethanol", "Nutriment", "Toxin"];

    private const float DeadlyDamage = 40f;

    // The last ones also work on the dead.
    private static readonly ProtoId<ReagentPrototype>[] DeadReagents = ["Bicaridine", "Ethanol", "Toxin", "Stasizium", "Nanites"];

    // The heart uses the same amount of each, but only of three at a time. Which ones is up to chance. They don't react with each other.
    private static readonly ProtoId<ReagentPrototype>[] HeartReagents = ["Bicaridine", "Dermaline", "Dylovene", "Epinephrine", "Toxin"];

    // Used up so slowly that nearly all of it is still in the blood when the test looks.
    private static readonly ProtoId<ReagentPrototype> Swallowed = "Bruizine";

    private const string BurnsInAir = "Plasmaman";

    private static readonly string[] NoStomach = ["Cyborg", "IPC", "Skeleton"];

    [SidedDependency(Side.Server)] private readonly SharedBodySystem _body = default!;
    [SidedDependency(Side.Server)] private readonly IRobustRandom _random = default!;

    private sealed record Case(string Name, EntProtoId Mob, float Damage, ProtoId<ReagentPrototype>? Reagent, float Amount, bool Lungs, string Control, Action<EntityUid>? Prepare = null)
    {
        /// <summary>What it gets as well, the same amount of each.</summary>
        public ProtoId<ReagentPrototype>[] More = [];

        public ProtoId<ReagentPrototype>[] Reagents => Reagent is { } reagent ? [reagent, ..More] : [];

        public EntityUid Uid;
    }

    private bool IsGas(ProtoId<ReagentPrototype> reagent)
    {
        return SProtoMan.Index(reagent).Metabolisms!.ContainsKey(Gas);
    }

    /// <summary>
    /// Gives every body its reagent, waits, and describes what became different from the bodies that got nothing.
    /// </summary>
    private async Task<SortedDictionary<string, Dictionary<string, double>>> Treat(List<Case> cases, int seed)
    {
        MedicinePatients patients = default!;
        await Server.WaitAssertion(() =>
        {
            _random.SetSeed(seed);
            foreach (var effect in SProtoMan.EnumeratePrototypes<ReagentPrototype>().SelectMany(reagent => reagent.Metabolisms?.Values.SelectMany(entry => entry.Effects) ?? []))
            {
                effect.Probability = 1f;
            }

            patients = MedicinePatients.CreateMap(SEntMan);
            foreach (var patient in cases)
            {
                patient.Uid = patients.Spawn(patient.Mob, patient.Damage);
                patient.Prepare?.Invoke(patient.Uid);
            }

            foreach (var patient in cases)
            {
                foreach (var reagent in patient.Reagents)
                {
                    if (patient.Lungs)
                        patients.AddToLungs(patient.Uid, reagent, patient.Amount);
                    else
                        patients.AddToBlood(patient.Uid, reagent, patient.Amount);
                }
            }
        });
        await RunSeconds(Seconds);

        var result = new SortedDictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        await Server.WaitAssertion(() =>
        {
            var faults = new List<string>();
            var controls = cases.Where(patient => patient.Reagent == null).ToLookup(patient => patient.Control);
            foreach (var patient in cases)
            {
                var look = patients.Look(patient.Uid, patient.Reagents, patient.Lungs);
                var control = patients.Look(controls[patient.Control].First().Uid, patient.Reagents, patient.Lungs);
                if (patient.Reagent == null)
                {
                    // Bodies that got nothing must all end up the same, or the numbers mean nothing.
                    result[$"(nothing) {patient.Control}"] = look;
                    faults.AddRange(Subtract(look, control).Select(entry => $"{patient.Name}: {entry.Key} by {entry.Value}"));
                    continue;
                }

                var changes = Subtract(look, control);
                if (look.Remove("Gone"))
                    changes = new Dictionary<string, double> { ["Gone"] = 1 };
                else if (patient.Amount * patient.Reagents.Length - changes.GetValueOrDefault("Left") is var used && Math.Abs(used) >= 0.01)
                    changes["Used"] = used;
                changes.Remove("Left");
                result.Add(patient.Name, changes);
            }

            patients.Clear();
            Assert.That(faults, Is.Empty, $"Bodies that got nothing differ:\n{string.Join('\n', faults)}");
        });
        return result;
    }

    private static Dictionary<string, double> Subtract(Dictionary<string, double> look, Dictionary<string, double> control)
    {
        return look.Keys.Union(control.Keys)
            .Select(key => (key, value: look.GetValueOrDefault(key) - control.GetValueOrDefault(key)))
            .Where(entry => Math.Abs(entry.value) >= (entry.key == Blood ? BloodTolerance : 0.05))
            .ToDictionary(entry => entry.key, entry => entry.value);
    }

    private static string Write(SortedDictionary<string, Dictionary<string, double>> results)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"# The difference to a body that got nothing, after {Seconds} seconds. That body itself is under (nothing). \"?\" depends on chance. Written by {nameof(MedicineTest)}.\n");
        foreach (var (name, values) in results)
        {
            text.Append(name).Append(':');
            foreach (var (key, value) in values.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                text.Append(CultureInfo.InvariantCulture, $" {key}={(double.IsNaN(value) ? "?" : value.ToString("0.##", CultureInfo.InvariantCulture))}");
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static Dictionary<string, Dictionary<string, double>> Read(string file)
    {
        return RecordedData.Read(file)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !line.StartsWith('#'))
            .Select(line => line.Split(": ", 2))
            .ToDictionary(
                line => line[0].TrimEnd(':'),
                line => line.ElementAtOrDefault(1)?.Split(' ').Select(entry => entry.Split('=')).ToDictionary(entry => entry[0], entry => entry[1] == "?" ? double.NaN : double.Parse(entry[1], CultureInfo.InvariantCulture)) ?? []);
    }

    private static double GetTolerance(string key, double value)
    {
        return Math.Max(key == Blood ? BloodTolerance : 0.15, Math.Abs(value) * 0.03);
    }

    /// <summary>
    /// Writes the file. Every case is done again with other seeds, and what doesn't come out the same is written as "?" and never
    /// compared: which reagent an organ takes first is up to chance, and some reagents turn into others inside the body.
    /// </summary>
    private async Task Record(string file, List<Case> cases)
    {
        var results = await Treat(cases, Seed);
        for (var i = 1; i < Repeats; i++)
        {
            foreach (var (name, again) in await Treat(cases, Seed + i))
            {
                var values = results[name];
                foreach (var key in values.Keys.Union(again.Keys).ToList())
                {
                    var value = values.GetValueOrDefault(key);
                    if (double.IsNaN(value) || Math.Abs(value - again.GetValueOrDefault(key)) > GetTolerance(key, value) / 2)
                        values[key] = double.NaN;
                }
            }
        }

        // What depends on chance with one patient does so with every other, even if it came out the same here.
        foreach (var kind in cases.Where(patient => patient.Reagent != null).GroupBy(patient => (string.Join(' ', patient.Reagents), patient.Lungs)))
        {
            var values = kind.Select(patient => results[patient.Name]).ToList();
            foreach (var key in values.SelectMany(value => value.Where(entry => double.IsNaN(entry.Value)).Select(entry => entry.Key)).ToHashSet())
            {
                values.ForEach(value => value[key] = double.NaN);
            }
        }

        RecordedData.Write(file, Write(results));
    }

    private async Task Compare(string file, List<Case> cases)
    {
        if (RecordedData.Rewrite)
            await Record(file, cases);

        var results = await Treat(cases, Seed + Repeats);
        var recorded = Read(file);
        var faults = new List<string>();
        foreach (var name in recorded.Keys.Union(results.Keys).Order(StringComparer.Ordinal))
        {
            if (!results.TryGetValue(name, out var now))
            {
                faults.Add($"{name}: is recorded but was not tested");
                continue;
            }

            if (!recorded.TryGetValue(name, out var before))
            {
                faults.Add($"{name}: is not recorded yet");
                continue;
            }

            foreach (var key in before.Keys.Union(now.Keys).Order(StringComparer.Ordinal))
            {
                var expected = before.GetValueOrDefault(key);
                var actual = now.GetValueOrDefault(key);
                // The air of the test sets them on fire. Whether the last flame comes just before or after the look is up to chance.
                if (name.Contains(BurnsInAir) && key is "Heat" or "Degrees" or "State" or "Speed")
                    continue;

                // Not a number means that it depends on chance.
                if (Math.Abs(expected - actual) > GetTolerance(key, expected))
                    faults.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: {key} was {expected:0.##} and is {actual:0.##}"));
            }
        }

        Assert.That(faults, Is.Empty, $"{faults.Count} differences to {file}, the first ones:\n{string.Join('\n', faults.Take(40))}");
    }

    [Test]
    [Description("Every reagent that a body can process, on a healthy, a hurt and a dying human. Gases are put into the lungs, everything else into the blood.")]
    public async Task EveryReagentOnAHuman()
    {
        var cases = new List<Case>();
        await Server.WaitPost(() =>
        {
            foreach (var (name, damage, amount) in Patients)
            {
                // Some at the start and some at the end.
                cases.AddRange(Enumerable.Range(0, 2).Select(_ => new Case(name, Human, damage, null, 0f, false, name)));
                foreach (var reagent in SProtoMan.EnumeratePrototypes<ReagentPrototype>().OrderBy(reagent => reagent.ID, StringComparer.Ordinal))
                {
                    if (reagent.Abstract || reagent.Metabolisms is not { } metabolisms)
                        continue;

                    if (metabolisms.Keys.Any(group => group != Gas))
                        cases.Add(new Case($"{reagent.ID} {name}", Human, damage, reagent.ID, amount, false, name));
                    if (metabolisms.ContainsKey(Gas))
                        cases.Add(new Case($"{reagent.ID} {name}, breathed", Human, damage, reagent.ID, amount, true, name));
                }

                cases.AddRange(Enumerable.Range(0, 2).Select(_ => new Case(name, Human, damage, null, 0f, false, name)));
            }
        });
        await Compare(ReagentsFile, cases);
    }

    [Test]
    [Description("Reagents that treat some species differently, on every species.")]
    public async Task SomeReagentsOnEverySpecies()
    {
        var cases = new List<Case>();
        await Server.WaitPost(() =>
        {
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(species => species.ID, StringComparer.Ordinal))
            {
                // A shadowling heals by itself in the dark, at another moment in every round, and a borg has nothing to put reagents into.
                if (species.ID == Shadowling || species.ID == Cyborg)
                    continue;

                cases.AddRange(Enumerable.Range(0, 2).Select(_ => new Case(species.ID, species.Prototype, 6f, null, 0f, false, species.ID)));
                cases.AddRange(SpeciesReagents.Select(reagent => new Case($"{species.ID} {reagent}", species.Prototype, 6f, reagent, 10f, false, species.ID)));
                cases.AddRange(SpeciesGases.Select(gas => new Case($"{species.ID} {gas}, breathed", species.Prototype, 6f, gas, 10f, true, species.ID)));
            }
        });
        await Compare(SpeciesFile, cases);
    }

    private void Remove(EntityUid body, Type kind)
    {
        var organ = _body.GetBodyOrgans(body).Single(organ => SEntMan.HasComponent(organ.Id, kind)).Id;
        // It stays next to the body, as after surgery.
        Assert.That(_body.RemoveOrgan(organ), kind.Name);
    }

    private void Replace<T>(EntityUid body, EntProtoId organ) where T : IComponent
    {
        var old = _body.GetBodyOrganEntityComps<T>(body).Single().Owner;
        var part = _body.GetParentPartOrNull(old)!.Value;
        Assert.That(_body.RemoveOrgan(old));
        SEntMan.DeleteEntity(old);
        // The only free place is the one of the old organ.
        Assert.That(_body.AddOrganToFirstValidSlot(part, SEntMan.SpawnAtPosition(organ, SEntMan.GetComponent<TransformComponent>(body).Coordinates)), organ.Id);
        Assert.That(_body.GetBodyOrganEntityComps<T>(body), Has.Count.EqualTo(1), organ.Id);
    }

    [Test]
    [Description("A human with one cybernetic organ.")]
    public async Task CyberneticOrgans()
    {
        var cases = new List<Case>();

        void Add<T>(EntProtoId[] organs, ProtoId<ReagentPrototype>[] reagents, bool lungs) where T : IComponent
        {
            foreach (var organ in organs)
            {
                void Prepare(EntityUid uid) => Replace<T>(uid, organ);
                cases.AddRange(Enumerable.Range(0, 2).Select(_ => new Case(organ, Human, 6f, null, 0f, false, organ, Prepare)));
                cases.AddRange(reagents.Select(reagent => new Case($"{organ} {reagent}{(lungs ? ", breathed" : string.Empty)}", Human, 6f, reagent, 10f, lungs, organ, Prepare)));
            }
        }

        Add<HeartComponent>(CyberneticHearts, CyberneticReagents, false);
        Add<LiverComponent>(CyberneticLivers, CyberneticReagents, false);
        Add<LungComponent>(CyberneticLungs, SpeciesGases, true);
        await Compare(CyberneticsFile, cases);
    }

    [Test]
    [Description("A human without an organ, or dead, or with more reagents than an organ can process at once.")]
    public async Task SpecialPatients()
    {
        var cases = new List<Case>();

        void Add(string name, float damage, ProtoId<ReagentPrototype>[] reagents, Action<EntityUid>? prepare = null)
        {
            cases.AddRange(Enumerable.Range(0, 2).Select(_ => new Case(name, Human, damage, null, 0f, false, name, prepare)));
            cases.AddRange(reagents.Select(reagent => new Case($"{name} {reagent}", Human, damage, reagent, 10f, false, name, prepare)));
        }

        foreach (var (name, organ) in Organs)
        {
            Add($"without {name}", 6f, OrganReagents, uid => Remove(uid, organ));
        }

        Add("dead", DeadlyDamage, DeadReagents);
        cases.AddRange(Enumerable.Range(0, 2).Select(_ => new Case("hurt", Human, 6f, null, 0f, false, "hurt")));
        cases.Add(new Case("hurt, five at once", Human, 6f, HeartReagents[0], 10f, false, "hurt") { More = HeartReagents[1..] });
        await Compare(SpecialFile, cases);
    }

    [Test]
    [Description("What anybody swallows goes from the stomach into the blood.")]
    public async Task SwallowedThingsReachTheBlood()
    {
        const float amount = 10f;
        MedicinePatients patients = default!;
        var swallowed = new Dictionary<string, (EntityUid Uid, float Amount)>();
        var arrived = new Dictionary<string, float>();
        await Server.WaitPost(() =>
        {
            patients = MedicinePatients.CreateMap(SEntMan);
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                var uid = patients.Spawn(species.Prototype, 0f);
                swallowed.Add(species.ID, (uid, patients.Swallow(uid, Swallowed, amount)));
            }
        });
        // It stays in the stomach for 20 seconds, and for 30 in an arachnid's.
        await RunSeconds(33f);
        await Server.WaitPost(() =>
        {
            foreach (var (species, (uid, _)) in swallowed)
            {
                arrived.Add(species, MedicinePatients.GetInBlood(SEntMan, uid, Swallowed));
            }

            patients.Clear();
        });

        Assert.Multiple(() =>
        {
            Assert.That(swallowed.Where(entry => entry.Value.Amount <= 0f).Select(entry => entry.Key), Is.EquivalentTo(NoStomach), "species without a stomach");
            foreach (var (species, (_, expected)) in swallowed)
            {
                Assert.That(arrived[species], Is.EqualTo(expected).Within(expected * 0.15f), species);
            }
        });
    }

    [Test]
    [Description("Which groups of reagents the organs of every species process, and that every group is processed at all.")]
    public async Task EveryGroupHasAnOrgan()
    {
        await Server.WaitAssertion(() =>
        {
            var reader = new MetabolizerReader(SEntMan, SProtoMan);
            var patients = MedicinePatients.CreateMap(SEntMan);
            var used = SProtoMan.EnumeratePrototypes<ReagentPrototype>()
                .Where(reagent => !reagent.Abstract)
                .SelectMany(reagent => reagent.Metabolisms?.Keys.Select(group => group.Id) ?? [])
                .ToHashSet();

            var text = new StringBuilder($"# What each organ processes. Written by {nameof(MedicineTest)}.\n");
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(species => species.ID, StringComparer.Ordinal))
            {
                var body = patients.Spawn(species.Prototype, 0f);
                var missing = used.Except(reader.GetGroups(body)).Order(StringComparer.Ordinal).ToList();
                text.Append($"species {species.ID}, does not process: {(missing.Count == 0 ? "nothing" : string.Join(' ', missing))}\n");
                foreach (var line in reader.DescribeBody(body))
                {
                    text.Append($"  {line}\n");
                }

                if (species.ID == HumanSpecies)
                    Assert.That(missing, Is.Empty, "Nothing in a human processes these groups of reagents.");
            }

            text.Append("loose organs\n");
            foreach (var line in reader.DescribeOrgans())
            {
                text.Append($"  {line}\n");
            }

            if (RecordedData.Rewrite)
                RecordedData.Write(OrgansFile, text.ToString());

            Assert.That(text.ToString().Split('\n'), Is.EqualTo(RecordedData.Read(OrgansFile).Split('\n')));
        });
    }
}
