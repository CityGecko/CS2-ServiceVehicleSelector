// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Serialization.Entities;
using Game;
using Game.City;
using Game.Economy;
using Game.Prefabs;
using Unity.Collections;
using Unity.Entities;

namespace ServiceVehicleSelector.Systems
{
    /// <summary>
    /// The chosen vehicles of each building, saved with the city. Vehicles are stored by name: a custom vehicle that is
    /// missing today is ignored and works again when its mod is back. Without this mod the game skips the block.
    /// </summary>
    public partial class VehicleChoiceSystem : GameSystemBase, IDefaultSerializable, ISerializable
    {
        private const int SaveVersion = 1;

        private readonly Dictionary<Entity, HashSet<string>> m_Choices = new Dictionary<Entity, HashSet<string>>();
        private readonly Dictionary<string, Entity> m_PrefabByName = new Dictionary<string, Entity>(StringComparer.Ordinal);
        private PrefabSystem m_PrefabSystem;
        private EntityQuery m_VehiclePrefabQuery;
        private int m_KnownPrefabs = -1;
        private CityConfigurationSystem m_City;

        /// <summary>Buildings whose parked vehicles are to be mixed anew, for the vehicle kind whose choice changed.</summary>
        public readonly HashSet<(Entity building, VehicleKind kind)> ToMix = new HashSet<(Entity, VehicleKind)>();

        /// <summary>Deliveries of one good that no ticked truck could take since the last change of the choice. Not saved.</summary>
        public struct Misfit
        {
            public int Count;

            /// <summary>The biggest of these loads.</summary>
            public int Load;

            /// <summary>What the ticked trucks can take of this good. 0: they may not carry it at all.</summary>
            public int Room;
        }

        private static readonly Dictionary<Resource, Misfit> s_NoMisfits = new Dictionary<Resource, Misfit>();
        private readonly Dictionary<Entity, Dictionary<Resource, Misfit>> m_Misfits = new Dictionary<Entity, Dictionary<Resource, Misfit>>();

        public IReadOnlyDictionary<Resource, Misfit> MisfitsOf(Entity building) =>
            m_Misfits.TryGetValue(building, out Dictionary<Resource, Misfit> found) ? found : s_NoMisfits;

        public void NoteMisfit(Entity building, Resource goods, int load, int room)
        {
            if (!m_Misfits.TryGetValue(building, out Dictionary<Resource, Misfit> all))
            {
                m_Misfits[building] = all = new Dictionary<Resource, Misfit>();
            }

            all.TryGetValue(goods, out Misfit m);
            all[goods] = new Misfit { Count = m.Count + 1, Load = Math.Max(m.Load, load), Room = room };
        }

        /// <summary>Raised with every change of a choice; the garages are then checked at once.</summary>
        public int Version { get; private set; }

        public bool IsEmpty => m_Choices.Count == 0;

        public List<Entity> Buildings => m_Choices.Keys.ToList();

        protected override void OnCreate()
        {
            base.OnCreate();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_City = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            m_VehiclePrefabQuery = GetEntityQuery(
                ComponentType.ReadOnly<VehicleData>(),
                ComponentType.ReadOnly<ObjectData>(),
                ComponentType.ReadOnly<PrefabData>());
            CreateTransferQuery();
        }

        protected override void OnUpdate()
        {
        }

        /// <summary>All vehicles the building could use for this fleet, sorted by name.</summary>
        public List<Entity> Candidates(in Fleet fleet) => Candidates(fleet, default);

        /// <summary>The vehicles the game itself chooses from: only those of the city's theme.</summary>
        public List<Entity> GameChoice(in Fleet fleet) => Candidates(fleet, m_City.defaultTheme);

        private List<Entity> Candidates(in Fleet fleet, Entity onlyTheme)
        {
            RefreshNames();
            var found = new List<KeyValuePair<string, Entity>>();
            foreach (KeyValuePair<string, Entity> p in m_PrefabByName)
            {
                if (ServiceFleets.Fits(EntityManager, p.Value, fleet) && ServiceFleets.IsAvailable(EntityManager, p.Value, onlyTheme))
                {
                    found.Add(p);
                }
            }

            found.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return found.Select(p => p.Value).ToList();
        }

        public bool HasChoice(Entity building) => m_Choices.ContainsKey(building);

        /// <summary>The chosen vehicles that can be used for this fleet now. Empty: the game chooses.</summary>
        public List<Entity> Chosen(Entity building, in Fleet fleet)
        {
            var list = new List<Entity>();
            if (!m_Choices.TryGetValue(building, out HashSet<string> names))
            {
                return list;
            }

            RefreshNames();
            foreach (string name in names)
            {
                if (m_PrefabByName.TryGetValue(name, out Entity prefab)
                    && ServiceFleets.Fits(EntityManager, prefab, fleet)
                    && ServiceFleets.IsAvailable(EntityManager, prefab))
                {
                    list.Add(prefab);
                }
            }

            return list;
        }

        /// <summary>Adds the vehicle to the building's choice or takes it out. Nothing left: the game chooses again.</summary>
        public void Toggle(Entity building, string prefabName)
        {
            if (!m_Choices.TryGetValue(building, out HashSet<string> names))
            {
                m_Choices[building] = names = new HashSet<string>(StringComparer.Ordinal);
            }

            if (!names.Remove(prefabName))
            {
                names.Add(prefabName);
            }

            RefreshNames();
            if (m_PrefabByName.TryGetValue(prefabName, out Entity prefab))
            {
                foreach (Fleet fleet in ServiceFleets.Of(EntityManager, building))
                {
                    if (ServiceFleets.Fits(EntityManager, prefab, fleet))
                    {
                        ToMix.Add((building, fleet.Kind));
                    }
                }
            }

            Changed(building);
        }

        /// <summary>The game chooses again everywhere in this city, parked vehicles included.</summary>
        public void ClearAll()
        {
            List<Entity> buildings = Buildings;
            foreach (Entity building in buildings.Where(b => EntityManager.Exists(b)))
            {
                foreach (Fleet fleet in ServiceFleets.Of(EntityManager, building))
                {
                    if (Chosen(building, fleet).Count > 0)
                    {
                        ToMix.Add((building, fleet.Kind));
                    }
                }
            }

            m_Choices.Clear();
            m_Misfits.Clear();
            Version++;
            Mod.log.Info($"Vehicle choice of {buildings.Count} buildings cleared");
        }

        private void Changed(Entity building)
        {
            m_Misfits.Remove(building);
            string now = "the game chooses";
            if (m_Choices.TryGetValue(building, out HashSet<string> names))
            {
                if (names.Count == 0)
                {
                    m_Choices.Remove(building);
                }
                else
                {
                    now = string.Join(", ", names);
                }
            }

            Version++;
            Mod.Detail($"Building {building.Index}: {now}");
        }

        /// <summary>Forgets demolished buildings, and residential ones that an older version still allowed.</summary>
        public void RemoveMissingBuildings()
        {
            foreach (Entity building in Buildings)
            {
                if (!EntityManager.Exists(building) || ServiceFleets.IsResidential(EntityManager, building))
                {
                    m_Choices.Remove(building);
                    m_Misfits.Remove(building);
                }
            }
        }

        private void RefreshNames()
        {
            int count = m_VehiclePrefabQuery.CalculateEntityCount();
            if (count == m_KnownPrefabs)
            {
                return;
            }

            m_KnownPrefabs = count;
            m_PrefabByName.Clear();
            using (NativeArray<Entity> prefabs = m_VehiclePrefabQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity prefab in prefabs)
                {
                    m_PrefabByName[m_PrefabSystem.GetPrefabName(prefab)] = prefab;
                }

                Trucks.FindTrailers(EntityManager, m_PrefabByName.Values);
            }
        }

        // ------------------------------------------------------------------ savegame

        public void Serialize<TWriter>(TWriter writer)
            where TWriter : IWriter
        {
            // Entities that no longer exist must not be written: the game would translate them to another entity.
            List<Entity> valid = Buildings.Where(b => EntityManager.Exists(b)).ToList();
            writer.Write(SaveVersion);
            writer.Write(valid.Count);
            foreach (Entity building in valid)
            {
                HashSet<string> names = m_Choices[building];
                writer.Write(building);
                writer.Write(names.Count);
                foreach (string name in names)
                {
                    writer.Write(name);
                }
            }

            Mod.log.Info($"Saved with the city: vehicle choice of {valid.Count} buildings");
        }

        public void Deserialize<TReader>(TReader reader)
            where TReader : IReader
        {
            Reset();
            reader.Read(out int version);
            if (version > SaveVersion)
            {
                Mod.log.Warn($"The vehicle choice was saved by a newer version (format {version}) and is not used");
                return;
            }

            reader.Read(out int buildings);
            for (int i = 0; i < buildings; i++)
            {
                reader.Read(out Entity building);
                reader.Read(out int count);
                var names = new HashSet<string>(StringComparer.Ordinal);
                for (int k = 0; k < count; k++)
                {
                    reader.Read(out string name);
                    names.Add(name);
                }

                if (building != Entity.Null && names.Count > 0)
                {
                    m_Choices[building] = names;
                }
            }

            Mod.log.Info($"Loaded with the city: vehicle choice of {m_Choices.Count} buildings");
        }

        /// <summary>New city, or a savegame without data of this mod.</summary>
        public void SetDefaults(Context context)
        {
            Reset();
        }

        private void Reset()
        {
            m_Choices.Clear();
            m_Misfits.Clear();
            ToMix.Clear();
            m_KnownPrefabs = -1;
            Version++;
        }
    }
}
