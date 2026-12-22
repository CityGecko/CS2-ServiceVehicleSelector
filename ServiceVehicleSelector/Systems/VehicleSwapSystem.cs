// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using Colossal.Entities;
using Game;
using Game.Common;
using Game.Economy;
using Game.Objects;
using Game.Pathfind;
using Game.Prefabs;
using Game.SceneFlow;
using Game.Simulation;
using Game.Tools;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using Ambulance = Game.Vehicles.Ambulance;
using FireEngine = Game.Vehicles.FireEngine;
using GarbageTruck = Game.Vehicles.GarbageTruck;
using Hearse = Game.Vehicles.Hearse;
using MaintenanceVehicle = Game.Vehicles.MaintenanceVehicle;
using PoliceCar = Game.Vehicles.PoliceCar;
using PostVan = Game.Vehicles.PostVan;
using PublicTransport = Game.Vehicles.PublicTransport;
using Taxi = Game.Vehicles.Taxi;

namespace ServiceVehicleSelector.Systems
{
    /// <summary>
    /// Makes the buildings use the chosen vehicles. The game picks vehicles inside compiled (Burst) jobs that cannot be
    /// changed, so this system exchanges them right afterwards:
    /// - a new vehicle becomes a chosen one in the frame it appears, before the game registers it anywhere;
    /// - a vehicle parked at the building is replaced by a chosen one;
    /// - after a click in the list the parked vehicles are mixed anew from all ticked ones. The game sends parked
    ///   vehicles out again and again, so without this a newly ticked one would hardly ever appear.
    /// Vehicles on the road finish their job and are replaced when they are back. If no chosen vehicle can do a job
    /// (for example clear snow), the game's vehicle goes, so a choice never stops a service.
    /// </summary>
    public partial class VehicleSwapSystem : GameSystemBase
    {
        /// <summary>Frames between two checks of the garages.</summary>
        private const int kGarageInterval = 64;

        /// <summary>Garage checks between two log lines (about a minute).</summary>
        private const int kLogInterval = 60;

        private VehicleChoiceSystem m_Choice;
        private PrefabSystem m_PrefabSystem;
        private EntityQuery m_NewVehicleQuery;
        private Unity.Mathematics.Random m_Random;
        private int m_SeenVersion;
        private int m_NextGarageCheck;
        private int m_NewExchanged;
        private int m_ParkedExchanged;
        private int m_LoggedExchanges;
        private int m_NextLog;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Choice = World.GetOrCreateSystemManaged<VehicleChoiceSystem>();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Random = new Unity.Mathematics.Random((uint)Environment.TickCount | 1u);
            m_NewVehicleQuery = GetEntityQuery(
                ComponentType.ReadOnly<Vehicle>(),
                ComponentType.ReadOnly<Created>(),
                ComponentType.ReadOnly<Owner>(),
                ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.Exclude<ParkedCar>(),
                ComponentType.Exclude<Temp>(),
                ComponentType.Exclude<Deleted>());
            CreateTruckQueries();
        }

        protected override void OnUpdate()
        {
            if ((m_Choice.IsEmpty && m_Choice.ToMix.Count == 0) || !GameManager.instance.gameMode.IsGame() || GameManager.instance.isGameLoading)
            {
                return;
            }

            try
            {
                if (!m_NewVehicleQuery.IsEmptyIgnoreFilter)
                {
                    SwapNewVehicles();
                }

                foreach ((Entity building, VehicleKind kind) in m_Choice.ToMix)
                {
                    MixParkedVehicles(building, kind);
                }

                m_Choice.ToMix.Clear();

                if (m_Choice.Version != m_SeenVersion || --m_NextGarageCheck <= 0)
                {
                    m_SeenVersion = m_Choice.Version;
                    m_NextGarageCheck = kGarageInterval;
                    m_Choice.RemoveMissingBuildings();
                    foreach (Entity building in m_Choice.Buildings)
                    {
                        ReplaceParkedVehicles(building);
                    }

                    LogProgress();
                }
            }
            catch (Exception ex)
            {
                // Stop instead of failing every frame: the game then simply chooses all vehicles itself.
                Enabled = false;
                Mod.log.Error(ex, "Vehicles could not be exchanged, the vehicle choice is off until the game is restarted");
            }
        }

        private string NameOf(Entity prefab) => m_PrefabSystem.GetPrefabName(prefab);

        /// <summary>The log shows whether vehicles are exchanged, without a line for each one.</summary>
        private void LogProgress()
        {
            int total = m_NewExchanged + m_ParkedExchanged;
            if (--m_NextLog <= 0 && total != m_LoggedExchanges)
            {
                m_NextLog = kLogInterval;
                m_LoggedExchanges = total;
                Mod.Detail($"Exchanged since the game started: {m_NewExchanged} new, {m_ParkedExchanged} parked vehicles");
            }
        }

        // ------------------------------------------------------------------ new vehicles

        private void SwapNewVehicles()
        {
            using (NativeArray<Entity> vehicles = m_NewVehicleQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity vehicle in vehicles)
                {
                    Entity building = BuildingOf(EntityManager.GetComponentData<Owner>(vehicle).m_Owner);
                    if (!m_Choice.HasChoice(building) || !FindFleet(building, vehicle, out Fleet fleet))
                    {
                        continue;
                    }

                    if (fleet.Kind == VehicleKind.DeliveryTruck)
                    {
                        if (SwapNewTruck(vehicle, building, fleet))
                        {
                            m_NewExchanged++;
                        }

                        continue;
                    }

                    Entity old = EntityManager.GetComponentData<PrefabRef>(vehicle).m_Prefab;
                    Entity chosen = Pick(building, NeedsForJob(fleet, vehicle), old);
                    if (chosen != Entity.Null)
                    {
                        MatchComponents(vehicle, old, chosen);
                        EntityManager.SetComponentData(vehicle, new PrefabRef(chosen));
                        ReturnSurplusMail(vehicle, building, chosen, fleet);
                        SetAbilities(vehicle, chosen, fleet);
                        m_NewExchanged++;
                        Mod.Detail($"Building {building.Index}: new {fleet.Kind}: {NameOf(old)} -> {NameOf(chosen)}");
                    }
                }
            }
        }

        /// <summary>The fleet, narrowed down to what the job of this new vehicle needs.</summary>
        private Fleet NeedsForJob(Fleet fleet, Entity vehicle)
        {
            switch (fleet.Kind)
            {
                case VehicleKind.PoliceCar:
                case VehicleKind.PoliceHelicopter:
                    if (EntityManager.TryGetBuffer(vehicle, true, out DynamicBuffer<ServiceDispatch> jobs) && jobs.Length != 0)
                    {
                        fleet.Police &= EntityManager.TryGetComponent(jobs[0].m_Request, out PoliceEmergencyRequest emergency)
                            ? emergency.m_Purpose
                            : PolicePurpose.Patrol;
                    }

                    break;
                case VehicleKind.Maintenance:
                    if (EntityManager.TryGetComponent(vehicle, out Target target))
                    {
                        var parks = GetComponentLookup<Game.Buildings.Park>(true);
                        var conditions = GetComponentLookup<Game.Net.NetCondition>(true);
                        var edges = GetComponentLookup<Game.Net.Edge>(true);
                        var surfaces = GetComponentLookup<Surface>(true);
                        var vehicles = GetComponentLookup<Vehicle>(true);
                        fleet.Maintenance = Game.Buildings.BuildingUtils.GetMaintenanceType(
                            target.m_Target, ref parks, ref conditions, ref edges, ref surfaces, ref vehicles);
                    }

                    break;
            }

            return fleet;
        }

        /// <summary>Two prefabs of a kind normally have the same components; differences are added and removed here.</summary>
        private void MatchComponents(Entity vehicle, Entity old, Entity chosen)
        {
            EntityArchetype from = EntityManager.GetComponentData<ObjectData>(old).m_Archetype;
            EntityArchetype to = EntityManager.GetComponentData<ObjectData>(chosen).m_Archetype;
            if (from == to)
            {
                return;
            }

            using (NativeArray<ComponentType> had = from.GetComponentTypes(Allocator.Temp))
            using (NativeArray<ComponentType> needed = to.GetComponentTypes(Allocator.Temp))
            {
                var keep = new HashSet<ComponentType>();
                foreach (ComponentType type in needed)
                {
                    keep.Add(type);
                    if (!EntityManager.HasComponent(vehicle, type))
                    {
                        EntityManager.AddComponent(vehicle, type);
                    }
                }

                foreach (ComponentType type in had)
                {
                    if (!keep.Contains(type))
                    {
                        EntityManager.RemoveComponent(vehicle, type);
                    }
                }
            }
        }

        /// <summary>Post vans are loaded when they are created: what does not fit any more goes back to the post office.</summary>
        private void ReturnSurplusMail(Entity vehicle, Entity building, Entity chosen, in Fleet fleet)
        {
            if (fleet.Kind != VehicleKind.PostVan || !EntityManager.HasBuffer<Resources>(building))
            {
                return;
            }

            PostVan van = EntityManager.GetComponentData<PostVan>(vehicle);
            int surplus = van.m_DeliveringMail - EntityManager.GetComponentData<PostVanData>(chosen).m_MailCapacity;
            if (surplus > 0)
            {
                van.m_DeliveringMail -= surplus;
                EntityManager.SetComponentData(vehicle, van);
                EconomyUtils.AddResources(Resource.LocalMail, surplus, EntityManager.GetBuffer<Resources>(building));
            }
        }

        /// <summary>Values the game copies from the prefab into the vehicle when it creates one.</summary>
        private void SetAbilities(Entity vehicle, Entity prefab, in Fleet fleet)
        {
            if (EntityManager.TryGetComponent(vehicle, out PoliceCar police))
            {
                police.m_PurposeMask = EntityManager.GetComponentData<PoliceCarData>(prefab).m_PurposeMask & fleet.Police;
                EntityManager.SetComponentData(vehicle, police);
            }
            else if (EntityManager.TryGetComponent(vehicle, out FireEngine engine))
            {
                engine.m_ExtinguishingAmount = EntityManager.GetComponentData<FireEngineData>(prefab).m_ExtinguishingCapacity;
                EntityManager.SetComponentData(vehicle, engine);
            }
        }

        // ------------------------------------------------------------------ parked vehicles

        private void ReplaceParkedVehicles(Entity building)
        {
            if (!EntityManager.TryGetBuffer(building, true, out DynamicBuffer<OwnedVehicle> buffer))
            {
                return;
            }

            // Copy: replacing a vehicle invalidates the buffer.
            using (NativeArray<OwnedVehicle> owned = buffer.ToNativeArray(Allocator.Temp))
            {
                foreach (OwnedVehicle item in owned)
                {
                    Entity vehicle = item.m_Vehicle;
                    if (!EntityManager.HasComponent<ParkedCar>(vehicle)
                        || EntityManager.HasComponent<Deleted>(vehicle)
                        || !FindFleet(building, vehicle, out Fleet fleet))
                    {
                        continue;
                    }

                    Entity chosen = Pick(building, fleet, EntityManager.GetComponentData<PrefabRef>(vehicle).m_Prefab);
                    if (chosen != Entity.Null)
                    {
                        ReplaceParked(building, vehicle, chosen, fleet);
                        m_ParkedExchanged++;
                    }
                }
            }
        }

        /// <summary>
        /// Spreads the ticked vehicles evenly over the parked ones of this kind. Nothing ticked any more:
        /// back to the vehicles the game would choose.
        /// </summary>
        private void MixParkedVehicles(Entity building, VehicleKind kind)
        {
            if (!EntityManager.TryGetBuffer(building, true, out DynamicBuffer<OwnedVehicle> buffer))
            {
                return;
            }

            int next = m_Random.NextInt(1000);
            using (NativeArray<OwnedVehicle> owned = buffer.ToNativeArray(Allocator.Temp))
            {
                foreach (OwnedVehicle item in owned)
                {
                    Entity vehicle = item.m_Vehicle;
                    if (!EntityManager.HasComponent<ParkedCar>(vehicle)
                        || EntityManager.HasComponent<Deleted>(vehicle)
                        || !FindFleet(building, vehicle, out Fleet fleet)
                        || fleet.Kind != kind)
                    {
                        continue;
                    }

                    List<Entity> wanted = m_Choice.Chosen(building, fleet);
                    if (wanted.Count == 0)
                    {
                        wanted = m_Choice.GameChoice(fleet);
                    }

                    if (wanted.Count == 0)
                    {
                        continue;
                    }

                    Entity prefab = wanted[next++ % wanted.Count];
                    if (prefab != EntityManager.GetComponentData<PrefabRef>(vehicle).m_Prefab)
                    {
                        ReplaceParked(building, vehicle, prefab, fleet);
                        m_ParkedExchanged++;
                    }
                }
            }
        }

        /// <summary>
        /// A new parked vehicle takes the place of the old one, created like the game does for a new building. The game
        /// then checks the parking space itself and looks for another one nearby if the new vehicle is too long.
        /// </summary>
        private void ReplaceParked(Entity building, Entity old, Entity prefab, in Fleet fleet)
        {
            EntityArchetype parked = EntityManager.GetComponentData<MovingObjectData>(prefab).m_StoppedArchetype;
            Entity vehicle;
            using (NativeArray<Entity> created = EntityManager.CreateEntity(parked, 1, Allocator.Temp))
            {
                vehicle = created[0];
            }

            ParkedCar place = EntityManager.GetComponentData<ParkedCar>(old);
            EntityManager.SetComponentData(vehicle, EntityManager.GetComponentData<Transform>(old));
            EntityManager.SetComponentData(vehicle, new PrefabRef(prefab));
            EntityManager.SetComponentData(vehicle, new PseudoRandomSeed(ref m_Random));
            EntityManager.SetComponentData(vehicle, place);
            EntityManager.AddComponentData(vehicle, new Owner(building));
            EntityManager.AddComponentData(vehicle, new FixParkingLocation(Entity.Null, vehicle));
            if (EntityManager.HasComponent<Unspawned>(old))
            {
                EntityManager.AddComponent<Unspawned>(vehicle);
            }

            switch (fleet.Kind)
            {
                case VehicleKind.PoliceCar:
                case VehicleKind.PoliceHelicopter:
                    CopyState<PoliceCar>(old, vehicle);
                    break;
                case VehicleKind.FireEngine:
                case VehicleKind.FireHelicopter:
                    CopyState<FireEngine>(old, vehicle);
                    break;
                case VehicleKind.Ambulance:
                case VehicleKind.MedicalHelicopter:
                    CopyState<Ambulance>(old, vehicle);
                    break;
                case VehicleKind.Hearse:
                    CopyState<Hearse>(old, vehicle);
                    break;
                case VehicleKind.GarbageTruck:
                    CopyState<GarbageTruck>(old, vehicle);
                    break;
                case VehicleKind.PostVan:
                    CopyState<PostVan>(old, vehicle);
                    break;
                case VehicleKind.Maintenance:
                    CopyState<MaintenanceVehicle>(old, vehicle);
                    break;
                case VehicleKind.Taxi:
                    CopyState<Taxi>(old, vehicle);
                    break;
                case VehicleKind.PrisonVan:
                    CopyState<PublicTransport>(old, vehicle);
                    EntityManager.AddComponent<PrisonerTransport>(vehicle);
                    break;
                case VehicleKind.EvacuationBus:
                    CopyState<PublicTransport>(old, vehicle);
                    EntityManager.AddComponent<EvacuatingTransport>(vehicle);
                    break;
            }

            SetAbilities(vehicle, prefab, fleet);
            EntityManager.AddComponent<Deleted>(old);
            if (place.m_Lane != Entity.Null && EntityManager.Exists(place.m_Lane))
            {
                EntityManager.AddComponent<PathfindUpdated>(place.m_Lane);
            }
        }

        private void CopyState<T>(Entity from, Entity to)
            where T : unmanaged, IComponentData
        {
            EntityManager.SetComponentData(to, EntityManager.GetComponentData<T>(from));
        }

        // ------------------------------------------------------------------ shared

        private bool FindFleet(Entity building, Entity vehicle, out Fleet fleet)
        {
            VehicleKind kind = ServiceFleets.KindOf(EntityManager, vehicle);
            if (kind != VehicleKind.None)
            {
                foreach (Fleet f in ServiceFleets.Of(EntityManager, building))
                {
                    if (f.Kind == kind)
                    {
                        fleet = f;
                        return true;
                    }
                }
            }

            fleet = default;
            return false;
        }

        /// <summary>A random chosen vehicle, or Null if the current one may stay (chosen itself, or nothing suitable chosen).</summary>
        private Entity Pick(Entity building, in Fleet fleet, Entity current)
        {
            List<Entity> chosen = m_Choice.Chosen(building, fleet);
            return chosen.Count == 0 || chosen.Contains(current) ? Entity.Null : chosen[m_Random.NextInt(chosen.Count)];
        }
    }
}
