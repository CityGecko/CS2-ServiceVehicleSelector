// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System;
using System.Collections.Generic;
using System.Linq;
using Colossal.Entities;
using Game.City;
using Game.Common;
using Game.Creatures;
using Game.Economy;
using Game.Objects;
using Game.Prefabs;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using DeliveryTruck = Game.Vehicles.DeliveryTruck;

namespace ServiceVehicleSelector.Systems
{
    /// <summary>
    /// Delivery trucks of companies, warehouses, garbage and post facilities. The game has already taken the goods from
    /// the stock when the truck appears, so the load is never changed: a truck is only exchanged if the chosen one may
    /// carry the goods and has room for all of them.
    /// </summary>
    public partial class VehicleSwapSystem
    {
        private CityConfigurationSystem m_City;
        private EntityQuery m_NewDriverQuery;
        private bool? m_KeepSmallTrucks;

        private void CreateTruckQueries()
        {
            m_City = World.GetOrCreateSystemManaged<CityConfigurationSystem>();
            m_NewDriverQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Creatures.Resident>(),
                ComponentType.ReadOnly<Created>(),
                ComponentType.ReadOnly<CurrentVehicle>(),
                ComponentType.ReadWrite<Relative>());
        }

        /// <summary>Companies own their trucks, but the choice belongs to the building they are in.</summary>
        private Entity BuildingOf(Entity owner)
        {
            return EntityManager.TryGetComponent(owner, out Game.Buildings.PropertyRenter renter) ? renter.m_Property : owner;
        }

        private bool SwapNewTruck(Entity truck, Entity building, in Fleet fleet)
        {
            var trailers = new List<Entity>();
            if (EntityManager.TryGetBuffer(truck, true, out DynamicBuffer<LayoutElement> layout))
            {
                for (int i = 0; i < layout.Length; i++)
                {
                    if (layout[i].m_Vehicle != truck)
                    {
                        trailers.Add(layout[i].m_Vehicle);
                    }
                }
            }

            // The whole load, wherever it is now, and what the truck is to bring back.
            var load = default(DeliveryTruck);
            var back = default(ReturnLoad);
            foreach (Entity part in trailers.Prepend(truck))
            {
                if (EntityManager.TryGetComponent(part, out DeliveryTruck t) && t.m_Amount > 0)
                {
                    load.m_Resource |= t.m_Resource;
                    load.m_Amount += t.m_Amount;
                }

                if (EntityManager.TryGetComponent(part, out ReturnLoad r) && r.m_Amount > 0)
                {
                    back.m_Resource |= r.m_Resource;
                    back.m_Amount += r.m_Amount;
                }
            }

            Resource goods = load.m_Resource | back.m_Resource;
            int amount = math.max(load.m_Amount, back.m_Amount);
            Entity old = EntityManager.GetComponentData<PrefabRef>(truck).m_Prefab;
            List<Entity> chosen = m_Choice.Chosen(building, fleet);
            if (goods == Resource.NoResource || chosen.Contains(old))
            {
                return false;
            }

            bool hasDriver = FindDriver(truck, out Entity driver);
            Entity oldTrailer = trailers.Count == 1 ? EntityManager.GetComponentData<PrefabRef>(trailers[0]).m_Prefab : Entity.Null;

            // All ways to do this job with a ticked vehicle; trailer Null: a truck that carries the goods itself.
            var options = new List<(Entity front, Entity trailer)>();
            foreach (Entity front in chosen)
            {
                if (!hasDriver && NeedsRider(front))
                {
                    continue;
                }

                if (Trucks.IsRigid(EntityManager, front))
                {
                    if (Trucks.HasRoom(EntityManager, front, goods, amount))
                    {
                        options.Add((front, Entity.Null));
                    }
                }
                else if (oldTrailer != Entity.Null && Trucks.CanPull(EntityManager, front, oldTrailer))
                {
                    options.Add((front, oldTrailer));
                }
                else if (trailers.Count == 0 && !KeepSmallTrucks())
                {
                    List<Entity> possible = Trucks.TrailersFor(EntityManager, front, goods, amount);
                    if (possible.Count > 0)
                    {
                        options.Add((front, possible[m_Random.NextInt(possible.Count)]));
                    }
                }
            }

            if (options.Count == 0)
            {
                NoteMisfit(building, NameOf(old, oldTrailer), chosen, goods, amount);
                return false;
            }

            (Entity prefab, Entity trailerPrefab) = options[m_Random.NextInt(options.Count)];
            MatchComponents(truck, old, prefab);
            EntityManager.SetComponentData(truck, new PrefabRef(prefab));
            if (hasDriver)
            {
                MoveDriver(truck, driver, prefab);
            }

            if (trailerPrefab == Entity.Null)
            {
                SetLoad(truck, load, back);
                if (trailers.Count > 0)
                {
                    EntityManager.RemoveComponent<LayoutElement>(truck);
                    foreach (Entity trailer in trailers)
                    {
                        EntityManager.DestroyEntity(trailer);
                    }
                }
            }
            else if (trailers.Count == 0)
            {
                AddTrailer(truck, trailerPrefab, load, back);
            }

            Mod.Detail($"Building {building.Index}: new {fleet.Kind}: {NameOf(old, oldTrailer)} -> {NameOf(prefab, trailerPrefab)}, {amount} {Trucks.GoodsNames(goods)}");
            return true;
        }

        private string NameOf(Entity front, Entity trailer) =>
            trailer == Entity.Null ? NameOf(front) : $"{NameOf(front)} + {NameOf(trailer)}";

        /// <summary>The player ticked trucks, but none could take this load: the tab tells so.</summary>
        private void NoteMisfit(Entity building, string kept, List<Entity> chosen, Resource goods, int amount)
        {
            if (chosen.Count == 0)
            {
                return;
            }

            int room = chosen.Max(c => Trucks.MaxLoad(EntityManager, c, goods));
            if (room < amount)
            {
                m_Choice.NoteMisfit(building, goods, amount, room);
                Mod.Detail($"Building {building.Index}: game's {kept} kept, {amount} {Trucks.GoodsNames(goods)}, ticked trucks take {room}");
            }
        }

        /// <summary>Moves the load from the truck to a new trailer, built like the game does it.</summary>
        private void AddTrailer(Entity truck, Entity prefab, DeliveryTruck load, ReturnLoad back)
        {
            Entity trailer;
            using (NativeArray<Entity> created = EntityManager.CreateEntity(EntityManager.GetComponentData<ObjectData>(prefab).m_Archetype, 1, Allocator.Temp))
            {
                trailer = created[0];
            }

            DeliveryTruckFlags state = EntityManager.GetComponentData<DeliveryTruck>(truck).m_State;
            EntityManager.SetComponentData(trailer, new DeliveryTruck { m_State = state & DeliveryTruckFlags.Loaded });
            EntityManager.SetComponentData(trailer, EntityManager.GetComponentData<Transform>(truck));
            EntityManager.SetComponentData(trailer, new PrefabRef(prefab));
            EntityManager.SetComponentData(trailer, new PseudoRandomSeed(ref m_Random));
            EntityManager.SetComponentData(trailer, new Controller(truck));
            if (EntityManager.TryGetComponent(truck, out TripSource source))
            {
                EntityManager.AddComponentData(trailer, source);
            }

            if (EntityManager.HasComponent<Unspawned>(truck))
            {
                EntityManager.AddComponent<Unspawned>(trailer);
            }

            SetLoad(trailer, load, back);
            SetLoad(truck, default, default);
            DynamicBuffer<LayoutElement> layout = EntityManager.AddBuffer<LayoutElement>(truck);
            layout.Clear();
            layout.Add(new LayoutElement(truck));
            layout.Add(new LayoutElement(trailer));
        }

        /// <summary>Sets goods and amount, the state of the vehicle stays.</summary>
        private void SetLoad(Entity vehicle, DeliveryTruck load, ReturnLoad back)
        {
            DeliveryTruck truck = EntityManager.GetComponentData<DeliveryTruck>(vehicle);
            truck.m_Resource = load.m_Resource;
            truck.m_Amount = load.m_Amount;
            EntityManager.SetComponentData(vehicle, truck);
            if (back.m_Amount > 0)
            {
                EntityManager.AddComponentData(vehicle, back);
            }
            else if (EntityManager.HasComponent<ReturnLoad>(vehicle))
            {
                EntityManager.RemoveComponent<ReturnLoad>(vehicle);
            }
        }

        // ------------------------------------------------------------------ driver

        private bool FindDriver(Entity truck, out Entity driver)
        {
            driver = Entity.Null;
            if (!EntityManager.HasBuffer<Passenger>(truck))
            {
                return false;
            }

            using (NativeArray<Entity> people = m_NewDriverQuery.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity person in people)
                {
                    if (EntityManager.GetComponentData<CurrentVehicle>(person).m_Vehicle == truck)
                    {
                        driver = person;
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The visible driver sits at a fixed place of the vehicle model: take the one of the new vehicle.</summary>
        private void MoveDriver(Entity truck, Entity driver, Entity prefab)
        {
            if (TryGetDriverSeat(prefab, out ActivityLocationElement seat))
            {
                Relative place = EntityManager.GetComponentData<Relative>(driver);
                place.m_Position = seat.m_Position;
                place.m_Rotation = seat.m_Rotation;
                EntityManager.SetComponentData(driver, place);
            }
            else
            {
                EntityManager.DestroyEntity(driver);
                EntityManager.RemoveComponent<Passenger>(truck);
            }
        }

        /// <summary>A motorbike without anybody on it would look wrong.</summary>
        private bool NeedsRider(Entity prefab)
        {
            return TryGetDriverSeat(prefab, out ActivityLocationElement seat)
                && (seat.m_ActivityMask.m_Mask & new ActivityMask(ActivityType.Biking).m_Mask) != 0;
        }

        /// <summary>The front seat on the driver's side (same choice as TripNeededSystem.CreatePassengers).</summary>
        private bool TryGetDriverSeat(Entity prefab, out ActivityLocationElement seat)
        {
            seat = default;
            if (!EntityManager.TryGetBuffer(prefab, true, out DynamicBuffer<ActivityLocationElement> places))
            {
                return false;
            }

            uint driving = new ActivityMask(ActivityType.Driving).m_Mask | new ActivityMask(ActivityType.Biking).m_Mask;
            bool left = m_City.leftHandTraffic;
            bool found = false;
            for (int i = 0; i < places.Length; i++)
            {
                ActivityLocationElement place = places[i];
                if ((place.m_ActivityMask.m_Mask & driving) == 0)
                {
                    continue;
                }

                ActivityFlags mirrored = left ? ActivityFlags.InvertLefthandTraffic : ActivityFlags.InvertRighthandTraffic;
                float x = (place.m_ActivityFlags & mirrored) != 0 ? -place.m_Position.x : place.m_Position.x;
                if ((math.abs(x) < 0.5f || x >= 0f == left) && (!found || place.m_Position.z > seat.m_Position.z))
                {
                    seat = place;
                    found = true;
                }
            }

            return found;
        }

        // ------------------------------------------------------------------ No Big Truck evo

        /// <summary>
        /// No Big Truck evo keeps semi-trailers away from some buildings. If it is active, a small truck never becomes a
        /// semi-trailer here; semi-trailers may still get another tractor.
        /// </summary>
        private bool KeepSmallTrucks()
        {
            if (m_KeepSmallTrucks == null)
            {
                Type mod = AppDomain.CurrentDomain.GetAssemblies()
                    .Where(a => a.GetName().Name == "NoBigTruck")
                    .Select(a => a.GetType("NoBigTruck.Rules.SemiSwapSystem", throwOnError: false))
                    .FirstOrDefault(t => t != null);
                m_KeepSmallTrucks = mod != null && World.GetExistingSystemManaged(mod) != null;
                Mod.log.Info($"No Big Truck evo: {(m_KeepSmallTrucks.Value ? "active, small trucks stay small" : "not active")}");
            }

            return m_KeepSmallTrucks.Value;
        }
    }
}
