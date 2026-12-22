// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Entities;
using Colossal.UI.Binding;
using Game.Economy;
using Game.Prefabs;
using Game.UI;
using Game.UI.InGame;
using Unity.Collections;
using Unity.Entities;

namespace ServiceVehicleSelector.Systems
{
    /// <summary>
    /// Data of the SVS tab in the info panel of a service building (UI module in /UI): the vehicles that fit, for each
    /// vehicle kind of the building, and which are chosen.
    /// </summary>
    public partial class VehicleChoiceSection : InfoSectionBase
    {
        private const string kTriggerGroup = "svs";

        private VehicleChoiceSystem m_Choice;
        private ImageSystem m_ImageSystem;
        private EntityQuery m_FactoryTypeQuery;
        private bool? m_AvoFound;
        private readonly List<Entry> m_Entries = new List<Entry>();

        // Counting the same buildings takes a moment in a big city with many shops: only after a change or every few seconds.
        private const float kCountInterval = 3f;
        private Entity m_CountedFor;
        private int m_CountedVersion;
        private float m_NextCount;
        private (int total, int different) m_SameInCity;
        private (int total, int different) m_SameInDistrict;

        private struct Entry
        {
            public VehicleKind Kind;
            public Resource Goods;
            public List<Entity> Candidates;
            public List<Entity> Chosen;
        }

        protected override string group => nameof(VehicleChoiceSection);

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Choice = World.GetOrCreateSystemManaged<VehicleChoiceSystem>();
            m_ImageSystem = World.GetOrCreateSystemManaged<ImageSystem>();
            m_FactoryTypeQuery = GetEntityQuery(
                ComponentType.ReadOnly<PrefabData>(),
                ComponentType.ReadOnly<IndustrialCompanyData>(),
                ComponentType.ReadOnly<IndustrialProcessData>(),
                ComponentType.Exclude<StorageCompanyData>(),
                ComponentType.Exclude<ExtractorCompanyData>());
            m_InfoUISystem.AddMiddleSection(this);
            AddBinding(new TriggerBinding<string>(kTriggerGroup, "toggle", Toggle));
            AddBinding(new TriggerBinding(kTriggerGroup, "copy", () => Transfer(m_Choice.Copy)));
            AddBinding(new TriggerBinding(kTriggerGroup, "paste", () => Transfer(m_Choice.Paste)));
            AddBinding(new TriggerBinding(kTriggerGroup, "applyCity", () => Transfer(b => m_Choice.ApplyTo(b, m_Choice.SameBuildings(b, Entity.Null)))));
            AddBinding(new TriggerBinding(kTriggerGroup, "applyDistrict", () => Transfer(ApplyToDistrict)));
        }

        private void Toggle(string prefabName)
        {
            // Only vehicles of the list shown: the selection may have changed since the click.
            if (m_Entries.Any(e => e.Candidates.Any(c => m_PrefabSystem.GetPrefabName(c) == prefabName)))
            {
                m_Choice.Toggle(selectedEntity, prefabName);
                m_InfoUISystem.RequestUpdate();
            }
        }

        private void Transfer(Action<Entity> action)
        {
            // The tab is only shown for buildings with vehicles to choose from.
            if (m_Entries.Count > 0)
            {
                action(selectedEntity);
                m_InfoUISystem.RequestUpdate();
            }
        }

        private void ApplyToDistrict(Entity building)
        {
            Entity district = m_Choice.DistrictOf(building);
            if (district != Entity.Null)
            {
                m_Choice.ApplyTo(building, m_Choice.SameBuildings(building, district));
            }
        }

        protected override void Reset()
        {
            m_Entries.Clear();
        }

        protected override void OnUpdate()
        {
            if (selectedEntity != Entity.Null && EntityManager.HasComponent<Game.Buildings.Building>(selectedEntity))
            {
                foreach (Fleet fleet in ServiceFleets.Of(EntityManager, selectedEntity))
                {
                    List<Entity> candidates = m_Choice.Candidates(fleet);
                    if (candidates.Count > 0)
                    {
                        m_Entries.Add(new Entry { Kind = fleet.Kind, Goods = fleet.Goods, Candidates = candidates, Chosen = m_Choice.Chosen(selectedEntity, fleet) });
                    }
                }
            }

            visible = m_Entries.Count > 0;
        }

        protected override void OnProcess()
        {
        }

        public override void OnWriteProperties(IJsonWriter writer)
        {
            writer.PropertyName("avo");
            writer.Write(IsAvoActive());
            writer.PropertyName("canPaste");
            writer.Write(m_Choice.CanPaste(selectedEntity));
            (string area, Resource product) = ServiceFleets.TryGetCompany(EntityManager, selectedEntity, out Entity company)
                ? ServiceFleets.TypeOf(EntityManager, company)
                : (string.Empty, Resource.NoResource);
            writer.PropertyName("area");
            writer.Write(area);
            writer.PropertyName("product");
            writer.Write(Trucks.GoodsNames(product));
            writer.PropertyName("madeOf");
            writer.Write(Trucks.GoodsNames(area == "Industrial" ? MadeOf(company) : Resource.NoResource));
            CountSame();
            WriteSame(writer, "city", m_SameInCity);
            WriteSame(writer, "district", m_SameInDistrict);
            IReadOnlyDictionary<Resource, VehicleChoiceSystem.Misfit> misfits = m_Choice.MisfitsOf(selectedEntity);
            writer.PropertyName("misfits");
            writer.ArrayBegin(misfits.Count);
            foreach (KeyValuePair<Resource, VehicleChoiceSystem.Misfit> misfit in misfits)
            {
                writer.TypeBegin("ServiceVehicleSelector.Misfit");
                // Name as in the game's texts (Resources.TITLE[...]); rarely two goods, for example mail in both directions.
                writer.PropertyName("goods");
                writer.Write(Trucks.GoodsNames(misfit.Key));
                writer.PropertyName("count");
                writer.Write(misfit.Value.Count);
                writer.PropertyName("load");
                writer.Write(misfit.Value.Load);
                writer.PropertyName("room");
                writer.Write(misfit.Value.Room);
                writer.TypeEnd();
            }

            writer.ArrayEnd();
            writer.PropertyName("kinds");
            writer.ArrayBegin(m_Entries.Count);
            foreach (Entry entry in m_Entries)
            {
                writer.TypeBegin("ServiceVehicleSelector.Kind");
                writer.PropertyName("id");
                writer.Write(entry.Kind.ToString());
                writer.PropertyName("vehicles");
                writer.ArrayBegin(entry.Candidates.Count);
                foreach (Entity vehicle in entry.Candidates)
                {
                    int capacity = entry.Kind == VehicleKind.DeliveryTruck ? Trucks.MaxLoad(EntityManager, vehicle, entry.Goods) : 0;
                    WriteVehicle(writer, vehicle, entry.Chosen.Contains(vehicle), capacity);
                }

                writer.ArrayEnd();
                writer.TypeEnd();
            }

            writer.ArrayEnd();
        }

        /// <summary>
        /// What a factory uses, if another type of factory makes the same: an oil refinery and a bio refinery both make
        /// petrochemicals. Otherwise nothing, the product tells the type.
        /// </summary>
        private Resource MadeOf(Entity company)
        {
            Entity own = EntityManager.GetComponentData<PrefabRef>(company).m_Prefab;
            if (!EntityManager.TryGetComponent(own, out IndustrialProcessData process))
            {
                return Resource.NoResource;
            }

            using (NativeArray<Entity> types = m_FactoryTypeQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity other in types)
                {
                    if (other != own && EntityManager.GetComponentData<IndustrialProcessData>(other).m_Output.m_Resource == process.m_Output.m_Resource)
                    {
                        return process.m_Input1.m_Resource | process.m_Input2.m_Resource;
                    }
                }
            }

            return Resource.NoResource;
        }

        /// <summary>Other buildings of the same type: how many there are and how many have another choice.</summary>
        private void CountSame()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (m_CountedFor == selectedEntity && m_CountedVersion == m_Choice.Version && now < m_NextCount)
            {
                return;
            }

            m_CountedFor = selectedEntity;
            m_CountedVersion = m_Choice.Version;
            m_NextCount = now + kCountInterval;

            List<Entity> city = m_Choice.SameBuildings(selectedEntity, Entity.Null);
            m_SameInCity = (city.Count, m_Choice.CountDifferent(selectedEntity, city));
            Entity district = m_Choice.DistrictOf(selectedEntity);
            List<Entity> near = district == Entity.Null ? new List<Entity>() : city.FindAll(b => m_Choice.DistrictOf(b) == district);
            m_SameInDistrict = (near.Count, m_Choice.CountDifferent(selectedEntity, near));
        }

        private void WriteSame(IJsonWriter writer, string name, (int total, int different) count)
        {
            writer.PropertyName(name);
            writer.TypeBegin("ServiceVehicleSelector.Same");
            writer.PropertyName("total");
            writer.Write(count.total);
            writer.PropertyName("different");
            writer.Write(count.different);
            writer.TypeEnd();
        }

        private void WriteVehicle(IJsonWriter writer, Entity vehicle, bool chosen, int capacity)
        {
            writer.TypeBegin("ServiceVehicleSelector.Vehicle");
            writer.PropertyName("prefab");
            writer.Write(m_PrefabSystem.GetPrefabName(vehicle));
            // Thumbnail URLs of the game only work in the editor; without an icon the UI shows the one of the kind (as AVO evo).
            writer.PropertyName("icon");
            writer.Write(ImageSystem.GetIcon(m_PrefabSystem.GetPrefab<PrefabBase>(vehicle)) ?? string.Empty);
            writer.PropertyName("chosen");
            writer.Write(chosen);
            writer.PropertyName("capacity");
            writer.Write(capacity);

            // Flag of the theme (European, North American) as in the vehicle choice of lines.
            var icons = new List<string>();
            if (EntityManager.TryGetBuffer(vehicle, true, out DynamicBuffer<ObjectRequirementElement> requirements))
            {
                for (int i = 0; i < requirements.Length; i++)
                {
                    Entity requirement = requirements[i].m_Requirement;
                    string icon = requirement == Entity.Null ? null : m_ImageSystem.GetThumbnail(requirement);
                    if (icon != null)
                    {
                        icons.Add(icon);
                    }
                }
            }

            writer.PropertyName("icons");
            writer.ArrayBegin(icons.Count);
            foreach (string icon in icons)
            {
                writer.Write(icon);
            }

            writer.ArrayEnd();
            writer.TypeEnd();
        }

        /// <summary>AVO evo is loaded: its window opens with the UI trigger "avo.openWith". No reference to AVO needed.</summary>
        private bool IsAvoActive()
        {
            if (m_AvoFound == null)
            {
                Type window = AppDomain.CurrentDomain.GetAssemblies()
                    .Where(a => a.GetName().Name == "AdvancedVehicleOptions")
                    .Select(a => a.GetType("AdvancedVehicleOptions.Systems.VehicleUISystem", throwOnError: false))
                    .FirstOrDefault(t => t != null);
                m_AvoFound = window != null && World.GetExistingSystemManaged(window) != null;
                Mod.log.Info($"AVO evo: {(m_AvoFound.Value ? "found, link shown" : "not active")}");
            }

            return m_AvoFound.Value;
        }
    }
}
