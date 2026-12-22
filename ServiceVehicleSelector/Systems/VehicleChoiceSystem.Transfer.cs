// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Entities;
using Game.Areas;
using Game.Common;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;

namespace ServiceVehicleSelector.Systems
{
    /// <summary>
    /// Hands the choice of one building on to others. Each vehicle kind is handled on its own: kinds the other building
    /// does not have are skipped, as are vehicles it cannot use. "Nothing ticked" is handed on as well.
    /// </summary>
    public partial class VehicleChoiceSystem
    {
        private EntityQuery m_ServiceBuildingQuery;
        private EntityQuery m_CompanyQuery;

        /// <summary>Copied choice, null before the first copy. Stays until the game is closed.</summary>
        private Dictionary<VehicleKind, List<Entity>> m_Clipboard;

        private void CreateTransferQuery()
        {
            m_CompanyQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Companies.CompanyData>(),
                ComponentType.ReadOnly<Game.Buildings.PropertyRenter>(),
                ComponentType.ReadOnly<Game.Vehicles.OwnedVehicle>(),
                ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.Exclude<Temp>(),
                ComponentType.Exclude<Deleted>());
            m_ServiceBuildingQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Game.Buildings.Building>(),
                    ComponentType.ReadOnly<PrefabRef>(),
                },
                Any = new[]
                {
                    ComponentType.ReadOnly<Game.Buildings.PoliceStation>(),
                    ComponentType.ReadOnly<Game.Buildings.FireStation>(),
                    ComponentType.ReadOnly<Game.Buildings.Hospital>(),
                    ComponentType.ReadOnly<Game.Buildings.DeathcareFacility>(),
                    ComponentType.ReadOnly<Game.Buildings.GarbageFacility>(),
                    ComponentType.ReadOnly<Game.Buildings.PostFacility>(),
                    ComponentType.ReadOnly<Game.Buildings.MaintenanceDepot>(),
                    ComponentType.ReadOnly<Game.Buildings.Prison>(),
                    ComponentType.ReadOnly<Game.Buildings.EmergencyShelter>(),
                    ComponentType.ReadOnly<Game.Buildings.TransportDepot>(),
                    ComponentType.ReadOnly<Game.Buildings.CargoTransportStation>(),
                },
                None = new[]
                {
                    ComponentType.ReadOnly<Temp>(),
                    ComponentType.ReadOnly<Deleted>(),
                },
            });
        }

        public void Copy(Entity building)
        {
            m_Clipboard = ChoiceByKind(building);
        }

        /// <summary>True if pasting would change something in this building.</summary>
        public bool CanPaste(Entity building) => m_Clipboard != null && Differs(building, m_Clipboard);

        public void Paste(Entity building)
        {
            if (m_Clipboard != null && Assign(building, m_Clipboard))
            {
                Changed(building);
            }
        }

        /// <summary>District of the building, Null if it is in none.</summary>
        public Entity DistrictOf(Entity building)
        {
            return EntityManager.TryGetComponent(building, out CurrentDistrict district) ? district.m_District : Entity.Null;
        }

        /// <summary>
        /// The other buildings of exactly the same type, in the whole city or (district set) in one district. Buildings of
        /// companies look different everywhere, so there the same company type counts, e.g. all bakeries.
        /// </summary>
        public List<Entity> SameBuildings(Entity building, Entity district)
        {
            var same = new List<Entity>();
            if (!EntityManager.TryGetComponent(building, out PrefabRef own))
            {
                return same;
            }

            if (ServiceFleets.TryGetCompany(EntityManager, building, out Entity company))
            {
                Entity type = EntityManager.GetComponentData<PrefabRef>(company).m_Prefab;
                using (NativeArray<Entity> companies = m_CompanyQuery.ToEntityArray(Allocator.Temp))
                {
                    foreach (Entity other in companies)
                    {
                        Entity property = EntityManager.GetComponentData<Game.Buildings.PropertyRenter>(other).m_Property;
                        if (other != company
                            && property != Entity.Null
                            && !ServiceFleets.IsResidential(EntityManager, property)
                            && EntityManager.GetComponentData<PrefabRef>(other).m_Prefab == type
                            && (district == Entity.Null || DistrictOf(property) == district))
                        {
                            same.Add(property);
                        }
                    }
                }

                return same;
            }

            using (NativeArray<Entity> buildings = m_ServiceBuildingQuery.ToEntityArray(Allocator.Temp))
            using (NativeArray<PrefabRef> prefabs = m_ServiceBuildingQuery.ToComponentDataArray<PrefabRef>(Allocator.Temp))
            {
                for (int i = 0; i < buildings.Length; i++)
                {
                    if (prefabs[i].m_Prefab == own.m_Prefab
                        && buildings[i] != building
                        && (district == Entity.Null || DistrictOf(buildings[i]) == district))
                    {
                        same.Add(buildings[i]);
                    }
                }
            }

            return same;
        }

        /// <summary>How many of these buildings have another choice than the given one.</summary>
        public int CountDifferent(Entity building, List<Entity> others)
        {
            if (others.Count == 0)
            {
                return 0;
            }

            Dictionary<VehicleKind, List<Entity>> choice = ChoiceByKind(building);
            return others.Count(o => Differs(o, choice));
        }

        public void ApplyTo(Entity building, List<Entity> others)
        {
            Dictionary<VehicleKind, List<Entity>> choice = ChoiceByKind(building);
            foreach (Entity other in others)
            {
                if (Assign(other, choice))
                {
                    Changed(other);
                }
            }
        }

        private Dictionary<VehicleKind, List<Entity>> ChoiceByKind(Entity building)
        {
            return ServiceFleets.Of(EntityManager, building).ToDictionary(f => f.Kind, f => Chosen(building, f));
        }

        /// <summary>The part of the copied vehicles this fleet can use; null: leave its choice alone.</summary>
        private List<Entity> Usable(Dictionary<VehicleKind, List<Entity>> choice, Fleet fleet)
        {
            if (!choice.TryGetValue(fleet.Kind, out List<Entity> vehicles))
            {
                return null;
            }

            List<Entity> usable = vehicles
                .Where(v => EntityManager.Exists(v) && ServiceFleets.Fits(EntityManager, v, fleet) && ServiceFleets.IsAvailable(EntityManager, v))
                .ToList();
            return usable.Count == 0 && vehicles.Count > 0 ? null : usable;
        }

        private bool Differs(Entity building, Dictionary<VehicleKind, List<Entity>> choice)
        {
            foreach (Fleet fleet in ServiceFleets.Of(EntityManager, building))
            {
                List<Entity> usable = Usable(choice, fleet);
                if (usable != null && !new HashSet<Entity>(usable).SetEquals(Chosen(building, fleet)))
                {
                    return true;
                }
            }

            return false;
        }

        private bool Assign(Entity building, Dictionary<VehicleKind, List<Entity>> choice)
        {
            bool changed = false;
            foreach (Fleet fleet in ServiceFleets.Of(EntityManager, building))
            {
                List<Entity> usable = Usable(choice, fleet);
                List<Entity> current = Chosen(building, fleet);
                if (usable == null || new HashSet<Entity>(usable).SetEquals(current))
                {
                    continue;
                }

                if (!m_Choices.TryGetValue(building, out HashSet<string> names))
                {
                    m_Choices[building] = names = new HashSet<string>(StringComparer.Ordinal);
                }

                foreach (Entity vehicle in current)
                {
                    names.Remove(m_PrefabSystem.GetPrefabName(vehicle));
                }

                foreach (Entity vehicle in usable)
                {
                    names.Add(m_PrefabSystem.GetPrefabName(vehicle));
                }

                ToMix.Add((building, fleet.Kind));
                changed = true;
            }

            return changed;
        }
    }
}
