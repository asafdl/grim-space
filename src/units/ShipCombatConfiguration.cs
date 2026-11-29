using GrimSpace.Math.Grid;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;
using GrimSpace.Units.Maneuvering;

namespace GrimSpace.Units;

public sealed record ShipCombatConfiguration(
	ShipLoadout Loadout,
	int CurrentHullPoints,
	FaceShieldPoints CurrentShieldPoints,
	int Initiative,
	ManeuverabilitySpec Maneuverability,
	HeatSpec Heat,
	int ShieldRegenerationPerTurn,
	int? HandoffBaseHullPoints,
	FaceShieldPoints? HandoffBaseShieldPoints);
