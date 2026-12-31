# SPDX-License-Identifier: AGPL-3.0-or-later
"""Says in words what a chemical does, like the guidebook of the game.

Every function here has the same content as the method of the same class in C# (EntityEffectGuidebookText and
EntityConditionGuidebookText). Values that a prototype leaves out are the defaults of that class. An effect that isn't
known here has no text, and `Effects.unknown` names it.
"""

import re

from gs_prototypes import TYPE, flag, num, seq, tidy
from gs_sprites import slugify

NO_MAXIMUM = 2147483648  # What the texts expect for "at least".

# Effects the game has no text for either.
SILENT = {"PopupMessage", "Oxygenate", "ModifyLungGas", "AdjustReagentsByGroup", "AdjustAlert", "StaminaDamage",
          "ModifySlimeComponent"}

# Effects whose text only needs the chance.
PLAIN = {
    "AdjustConsciousness": "reagent-effect-guidebook-adjust-consciousness",
    "AdjustPainFeels": "reagent-effect-guidebook-suppress-pain",
    "BlindNonShadowling": "reagent-effect-guidebook-blind-non-sling",
    "CauseZombieInfection": "entity-effect-guidebook-cause-zombie-infection",
    "CleanBloodstream": "entity-effect-guidebook-clean-bloodstream",
    "DropItemsEntityEffect": "reagent-effect-guidebook-drop-items",
    "Drunk": "entity-effect-guidebook-drunk",
    "Explosion": "entity-effect-guidebook-explosion",
    "Flammable": "entity-effect-guidebook-flammable-reaction",
    "HealShadowling": "reagent-effect-guidebook-heal-sling",
    "Ignite": "entity-effect-guidebook-ignite",
    "Jitter": "entity-effect-guidebook-jittering",
    "MakeSentient": "entity-effect-guidebook-make-sentient",
    "PlantCryoxadone": "entity-effect-guidebook-plant-cryoxadone",
    "PlantDestroySeeds": "entity-effect-guidebook-plant-seeds-remove",
    "PlantDiethylamine": "entity-effect-guidebook-plant-diethylamine",
    "PlantRestoreSeeds": "entity-effect-guidebook-plant-seeds-add",
    "RandomSpeciesChange": "reagent-effect-guidebook-change-species-random",
    "ResetNarcolepsy": "entity-effect-guidebook-reset-narcolepsy",
    "SexChange": "reagent-effect-guidebook-sex-change",
    "SuppressPain": "reagent-effect-guidebook-suppress-pain",
    "Vomit": "entity-effect-guidebook-vomit",
}

# Attributes of plants that are better low than high.
BETTER_LOW = {"Toxins", "Pests", "LowHeatTolerance", "Production", "NutrientConsumption", "LowPressureTolerance", "Weeds",
              "WaterConsumption", "Maturation"}


def sign(number):
    return (number > 0) - (number < 0)


def seconds(value, default=0.0):
    """A time span: "5", "5s", "2m"."""
    found = re.fullmatch(r"\s*(-?[\d.]+)\s*([a-z]*)\s*", str(value if value not in (None, "") else default).lower())
    factor = {"": 1, "s": 1, "ms": 0.001, "m": 60, "min": 60, "h": 3600}.get(found[2]) if found else None
    if factor is None:
        raise ValueError(f"unknown time {value!r}")
    return float(found[1]) * factor


class Effects:
    def __init__(self, protos, texts):
        self.protos = protos
        self.texts = texts
        self.unknown = set()

    # Names

    def named(self, kind, ident):
        proto = self.protos.get(kind, ident)
        return self.texts.get(proto["name"]) if proto and proto.get("name") else ident

    def reagent(self, ident):
        return self.named("reagent", ident)

    # Damage

    def damage(self, data):
        """type -> amount of a DamageSpecifier. Damage of a group is shared by its types."""
        data = data if isinstance(data, dict) else {}
        result = {kind: num(amount) for kind, amount in (data.get("types") or {}).items()}
        for group, amount in (data.get("groups") or {}).items():
            kinds = seq((self.protos.get("damageGroup", group) or {}).get("damageTypes"))
            left = round(num(amount) * 100)
            for index, kind in enumerate(kinds):
                # The last ones get what can't be shared evenly, in steps of 0.01.
                share = int(left / (len(kinds) - index))
                left -= share
                result[kind] = result.get(kind, 0) + share / 100
        return result

    def _changes(self, amounts, kind):
        parts = [self.texts.get("health-change-display", kind=self.named(kind, name), amount=abs(amount),
                                deltasign=sign(amount))
                 for name, amount in amounts.items() if amount]
        heals, deals = any(a < 0 for a in amounts.values()), any(a > 0 for a in amounts.values())
        return self.texts.join_and(parts), "both" if heals and deals else "heals" if heals else "deals" if deals else "none"

    # Effects

    def effect(self, data):
        """The bare text of an effect, or None."""
        kind = data.get(TYPE)
        texts, chance = self.texts, num(data.get("probability"), 1.0)
        amount = num(data.get("amount"))

        if kind in SILENT:
            return None
        if kind in PLAIN:
            return texts.get(PLAIN[kind], chance=chance)
        if kind == "HealthChange":
            changes, way = self._changes(self.damage(data.get("damage")), "damageType")
            return texts.get("entity-effect-guidebook-health-change", chance=chance, changes=changes, healsordeals=way)
        if kind == "EvenHealthChange":
            amounts = {name: num(value) for name, value in (data.get("damage") or {}).items() if name != TYPE}
            changes, way = self._changes(amounts, "damageGroup")
            return texts.get("entity-effect-guidebook-even-health-change", chance=chance, changes=changes, healsordeals=way)
        if kind in ("AdjustReagent", "AddReagentToBlood"):
            message = "entity-effect-guidebook-adjust-reagent-reagent" if kind == "AdjustReagent" else \
                "reagent-effect-guidebook-add-to-chemicals"
            return texts.get(message, chance=chance, deltasign=sign(amount), reagent=self.reagent(data.get("reagent")),
                             amount=abs(amount))
        if kind == "AdjustTemperature":
            return texts.get("entity-effect-guidebook-adjust-temperature", chance=chance, deltasign=sign(amount), amount=amount)
        if kind == "AdjustSolutionThermalEnergy":
            if sign(num(data.get("delta"))) > 0 and not data.get("maxTemp"):
                return None  # The game writes "at most infinite k".
            return texts.get("entity-effect-guidebook-adjust-solution-temperature-effect", chance=chance,
                             deltasign=sign(num(data.get("delta"))), mintemp=num(data.get("minTemp")),
                             maxtemp=num(data.get("maxTemp")))
        if kind == "Satiate":
            return texts.get("entity-effect-guidebook-satiate", chance=chance, relative=num(data.get("factor"), 1.5) / 3,
                             type=self.named("satiationType", data.get("satiationType")))
        if kind == "Emote":
            if not flag(data.get("showInGuidebook")):
                return None
            return texts.get("entity-effect-guidebook-emote", chance=chance, emote=self.named("emote", data.get("emote")))
        if kind == "ModifyBleed":
            return texts.get("entity-effect-guidebook-modify-bleed-amount", chance=chance,
                             deltasign=sign(num(data.get("amount"), -1.0)))
        if kind == "ModifyBloodLevel":
            return texts.get("entity-effect-guidebook-modify-blood-level", chance=chance,
                             deltasign=sign(num(data.get("amount"), 1.0)))
        if kind == "EyeDamage":
            return texts.get("entity-effect-guidebook-eye-damage", chance=chance, deltasign=sign(num(data.get("amount"), -1)))
        if kind == "TakeStaminaDamage":
            amount = num(data.get("amount"), 10)
            return texts.get("reagent-effect-guidebook-deal-stamina-damage", chance=chance, amount=abs(amount),
                             deltasign=sign(amount), immediate=flag(data.get("immediate")))
        if kind == "Electrocute":
            return texts.get("entity-effect-guidebook-electrocute", chance=chance, time=seconds(data.get("electrocuteTime"), 2),
                             stuns=num(data.get("siemensCoefficient"), 1) > 0.5)
        if kind == "ReduceRotting":
            return texts.get("entity-effect-guidebook-reduce-rotting", chance=chance, time=seconds(data.get("seconds"), 10))
        if kind == "CureZombieInfection":
            name = "innoculate" if flag(data.get("innoculate")) else "cure"
            return texts.get(f"entity-effect-guidebook-{name}-zombie-infection", chance=chance)
        if kind == "DnaImprint":
            return texts.get(data.get("guidebookText"), chance=chance)
        if kind == "DiseaseProgressChange":
            return texts.get("reagent-effect-guidebook-disease-progress-change", chance=chance,
                             type=self.named("diseaseType", data.get("affectedType")),
                             amount=num(data.get("progressModifier"), -0.02))
        if kind == "MutateDiseases":
            return texts.get("reagent-effect-guidebook-disease-mutate", amount=num(data.get("mutationRate"), 0.05))
        if kind == "ImmunityModifier":
            return texts.get("reagent-effect-guidebook-immunity-modifier", chance=chance,
                             gainrate=num(data.get("gainRateModifier"), 0.002),
                             strength=num(data.get("strengthModifier"), 0.02), time=num(data.get("statusLifetime"), 2))
        if kind == "ChangeFactionEntityEffect":
            return texts.get("reagent-effect-guidebook-change-faction", faction=data.get("newFaction"))
        if kind == "SpeciesChange":
            return texts.get("reagent-effect-guidebook-change-species", species=data.get("newSpecies"))
        if kind == "RemoveComponentEffect":
            return texts.get(data["locale"], chance=chance) if data.get("locale") else None
        if kind == "Polymorph":
            entity = ((self.protos.get("polymorph", data.get("prototype")) or {}).get("configuration") or {}).get("entity")
            if not entity:
                return texts.maybe("entity-effect-guidebook-make-random-polymorph", chance=chance)
            return texts.get("entity-effect-guidebook-make-polymorph", chance=chance,
                             entityname=texts.entity(self.protos, entity).name)
        if kind in ("ModifyStatusEffect", "ModifyParalysis", "ModifyKnockdown", "MovementSpeedModifier"):
            return self._status(kind, data, chance)
        if kind in ("NitriumMovespeedModifier", "NitrousMovespeedModifier"):
            return texts.get("entity-effect-guidebook-movespeed-modifier", chance=chance,
                             sprintspeed=num(data.get("speedModifier"), 1), time=seconds(data.get("time"), 6))
        if kind == "RobustHarvest":
            return texts.get("entity-effect-guidebook-plant-robust-harvest", chance=chance,
                             seedlesstreshold=num(data.get("potencySeedlessThreshold"), 30),
                             limit=num(data.get("potencyLimit"), 50), increase=num(data.get("potencyIncrease"), 3))
        if kind == "PlantChangeTraits":
            trait = f"mutation-plant-noun-{slugify(data.get('trait', '').removeprefix('PlantTrait'))}"
            if not texts.has(trait):
                self.unknown.add(f"{kind} {data.get('trait')}")
                return None
            return texts.get("entity-effect-guidebook-plant-change-trait", change=data.get("type") or "Toggle", chance=chance,
                             trait=texts.get(trait))
        if kind and re.match(r"PlantAdjust|PlantAffectGrowth", kind):
            attribute = kind.removeprefix("PlantAdjust") if kind != "PlantAffectGrowth" else "Growth"
            name = f"plant-attribute-{slugify(attribute)}"
            if texts.has(name):
                return texts.get("entity-effect-guidebook-plant-attribute", chance=chance, attribute=texts.get(name),
                                 amount=f"{amount:.2f}", positive=(attribute not in BETTER_LOW) == (amount > 0))
        self.unknown.add(str(kind))
        return None

    def _status(self, kind, data, chance):
        texts = self.texts
        forever = data.get("time") == ""
        time = None if forever else seconds(data.get("time"), 2)
        change = (data.get("type") or "Update").lower()
        if kind != "ModifyStatusEffect" and forever:
            return None
        if kind == "ModifyParalysis":
            return texts.get("entity-effect-guidebook-paralyze", chance=chance, time=time)
        if kind == "ModifyKnockdown":
            return texts.get("entity-effect-guidebook-knockdown", chance=chance, type=change, time=time)
        if kind == "MovementSpeedModifier":
            return texts.get("entity-effect-guidebook-movespeed-modifier", chance=chance, time=time,
                             sprintspeed=num(data.get("sprintSpeedModifier"), 1))
        effect = data.get("effectProto")
        name, delay = texts.entity(self.protos, effect).name, seconds(data.get("delay"))
        if forever:
            return texts.get("entity-effect-guidebook-status-effect-indef", chance=chance, type=change, key=name, delay=delay)
        if self.protos.component(effect, "TimedComponentsStatusEffect") is not None:
            return texts.get("entity-effect-guidebook-status-effect-old", chance=chance, type=change, time=time, key=name)
        return texts.get("entity-effect-guidebook-status-effect", chance=chance, type=change, time=time, key=name, delay=delay)

    # Conditions

    def condition(self, data):
        """The text of a condition. Empty if the game has none."""
        kind, texts, inverted = data.get(TYPE), self.texts, flag(data.get("inverted"))

        def between(message, lowest=0.0, factor=1.0, **more):
            highest = num(data["max"]) * factor if data.get("max") else NO_MAXIMUM
            return texts.get(message, min=num(data.get("min"), lowest) * factor, max=highest, **more)

        if kind == "MetabolizerTypeCondition":
            names = texts.join_or([self.named("metabolizerType", ident) for ident in seq(data.get("type"))])
            return texts.get("entity-condition-guidebook-organ-type", name=names, shouldhave=not inverted)
        if kind == "ReagentCondition":
            return between("entity-condition-guidebook-reagent-threshold", reagent=self.reagent(data.get("reagent")))
        if kind == "BloodReagentThresholdCondition":
            reagent = self.reagent(data["reagent"]) if data.get("reagent") else texts.get("entity-condition-guidebook-this-reagent")
            return between("entity-condition-guidebook-blood-reagent-threshold", reagent=reagent)
        if kind == "TemperatureCondition":
            return between("entity-condition-guidebook-body-temperature")
        if kind == "TotalDamageCondition":
            return between("entity-condition-guidebook-total-damage")
        if kind == "BloodLevelCondition":
            return between("entity-condition-guidebook-bloodlevel", 0.5, 100.0)
        if kind == "SatiationCondition":
            return between("entity-condition-guidebook-total-satiation",
                           type=self.named("satiationType", data.get("satiationType")))
        if kind == "PressureThresholdCondition":
            return between("reagent-effect-condition-pressure-threshold")
        if kind in ("StaminaDamageThreshold", "UniqueBloodstreamChemThreshold"):
            return between("reagent-effect-condition-guidebook-" + (
                "stamina-damage-threshold" if kind == "StaminaDamageThreshold" else "unique-bloodstream-chem-threshold"), -1.0)
        if kind == "MobStateCondition":
            return texts.get("entity-condition-guidebook-mob-state-condition", state=slugify(data.get("mobstate") or "Alive"))
        if kind == "TagCondition":
            return texts.get("entity-condition-guidebook-has-tag", tag=data.get("tag"), invert=inverted)
        if kind == "HasComponentCondition":
            if not data.get("guidebookComponentName"):
                return ""
            return texts.get("reagent-effect-condition-guidebook-has-component",
                             comp=texts.get(data["guidebookComponentName"]), invert=inverted)
        if kind == "WhitelistCondition":
            return texts.get(data["guidebookDescription"]) if data.get("guidebookDescription") else ""
        if kind == "TypedDamageThresholdCondition":
            return texts.get("reagent-effect-condition-guidebook-typed-damage-threshold", inverse=inverted,
                             changes=self.texts.join_and(self._typed_damage(data.get("damage"))))
        self.unknown.add(str(kind))
        return ""

    def _typed_damage(self, data):
        """Whole groups are named as groups, what is left as types."""
        left, parts = self.damage(data), []

        def show(kind, name, amount):
            parts.append(self.texts.get("health-change-display", kind=self.named(kind, name), amount=amount, deltasign=1))

        def smooth(number):
            return round(number) if abs(number - round(number)) < 0.02 else round(number, 2)

        for group, proto in self.protos.all("damageGroup"):
            kinds = seq(proto.get("damageTypes"))
            lowest = min((left.get(kind, 0) for kind in kinds), default=0)
            if lowest <= 0:
                continue
            show("damageGroup", group, smooth(lowest * len(kinds)))
            for kind in kinds:
                left[kind] = smooth(left[kind] - lowest)
        for kind, amount in left.items():
            if amount > 0:
                show("damageType", kind, amount)
        return parts

    # Whole sentences

    def describe(self, data, reagent, rate):
        """The sentence for an effect of a chemical, as rich text, or None if it has none."""
        effect = self.effect(data)
        if effect is None:
            return None
        conditions = [text for text in (self.condition(c) for c in seq(data.get("conditions"))) if text]
        return self.texts.get("guidebook-reagent-effect-description", reagent=reagent, effect=effect,
                              quantity=float(tidy(num(data.get("minScale")) * rate)),
                              chance=num(data.get("probability"), 1.0), conditionCount=len(conditions),
                              conditions=self.texts.join_and(conditions))

    def of_reagent(self, ident):
        """([(group, rate, sentences)], sentences for plants)."""
        proto = self.protos.get("reagent", ident) or {}
        name, groups = self.reagent(ident), []
        for group, data in (proto.get("metabolisms") or {}).items():
            if group == TYPE:
                continue
            rate = num(data.get("metabolismRate"), 0.5)
            sentences = [text for text in (self.describe(e, name, rate) for e in seq(data.get("effects"))) if text]
            if sentences:
                groups.append((self.named("metabolismGroup", group), rate, sentences))
        plants = [text for text in (self.describe(e, name, 1.0) for e in seq(proto.get("plantMetabolism"))) if text]
        return groups, plants
