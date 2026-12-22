// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System.Collections.Generic;
using Colossal.Entities;
using Game.Economy;
using Game.Prefabs;
using Unity.Entities;

namespace ServiceVehicleSelector
{
    /// <summary>
    /// Delivery trucks as the game builds them: either one vehicle that carries the goods itself, or a tractor without
    /// cargo space and a trailer that carries them. The player chooses the front vehicle, the trailer follows from the goods.
    /// </summary>
    public static class Trucks
    {
        /// <summary>All trailers with cargo space; kept up to date by VehicleChoiceSystem.</summary>
        private static readonly List<Entity> s_Trailers = new List<Entity>();

        public static void FindTrailers(EntityManager em, IEnumerable<Entity> vehiclePrefabs)
        {
            s_Trailers.Clear();
            foreach (Entity prefab in vehiclePrefabs)
            {
                if (em.HasComponent<CarTrailerData>(prefab)
                    && em.TryGetComponent(prefab, out DeliveryTruckData truck)
                    && truck.m_CargoCapacity > 0
                    && !(em.TryGetComponent(prefab, out CarTractorData tractor) && tractor.m_FixedTrailer != Entity.Null))
                {
                    s_Trailers.Add(prefab);
                }
            }
        }

        /// <summary>Carries the goods itself (no tractor, no trailer).</summary>
        public static bool IsRigid(EntityManager em, Entity prefab)
        {
            return em.HasComponent<CarData>(prefab)
                && !em.HasComponent<CarTrailerData>(prefab)
                && em.TryGetComponent(prefab, out DeliveryTruckData truck)
                && truck.m_CargoCapacity > 0
                && !(em.TryGetComponent(prefab, out CarTractorData tractor) && tractor.m_FixedTrailer != Entity.Null);
        }

        public static bool IsTractor(EntityManager em, Entity prefab)
        {
            return em.HasComponent<CarTractorData>(prefab)
                && !em.HasComponent<CarTrailerData>(prefab)
                && em.TryGetComponent(prefab, out DeliveryTruckData truck)
                && truck.m_CargoCapacity == 0;
        }

        /// <summary>True if this front vehicle can carry at least one of the goods.</summary>
        public static bool CarriesAny(EntityManager em, Entity prefab, Resource goods)
        {
            if (IsRigid(em, prefab))
            {
                return (em.GetComponentData<DeliveryTruckData>(prefab).m_TransportedResources & goods) != 0;
            }

            if (IsTractor(em, prefab))
            {
                foreach (Entity trailer in s_Trailers)
                {
                    if (CanPull(em, prefab, trailer)
                        && (em.GetComponentData<DeliveryTruckData>(trailer).m_TransportedResources & goods) != 0
                        && ServiceFleets.IsAvailable(em, trailer))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>True if this vehicle has room for the whole load and may carry all of these goods.</summary>
        public static bool HasRoom(EntityManager em, Entity prefab, Resource goods, int amount)
        {
            DeliveryTruckData truck = em.GetComponentData<DeliveryTruckData>(prefab);
            return (truck.m_TransportedResources & goods) == goods && truck.m_CargoCapacity >= amount;
        }

        /// <summary>Trailers this tractor can pull that have room for the whole load.</summary>
        public static List<Entity> TrailersFor(EntityManager em, Entity tractor, Resource goods, int amount)
        {
            return s_Trailers.FindAll(t => CanPull(em, tractor, t) && HasRoom(em, t, goods, amount) && ServiceFleets.IsAvailable(em, t));
        }

        /// <summary>
        /// The biggest load this front vehicle can take of these goods (any of them), for a tractor with the best trailer.
        /// 0: it may not carry them.
        /// </summary>
        public static int MaxLoad(EntityManager em, Entity prefab, Resource goods)
        {
            DeliveryTruckData truck = em.GetComponentData<DeliveryTruckData>(prefab);
            if (IsRigid(em, prefab))
            {
                return (truck.m_TransportedResources & goods) != 0 ? truck.m_CargoCapacity : 0;
            }

            int max = 0;
            if (IsTractor(em, prefab))
            {
                foreach (Entity trailer in s_Trailers)
                {
                    DeliveryTruckData back = em.GetComponentData<DeliveryTruckData>(trailer);
                    if (back.m_CargoCapacity > max
                        && (back.m_TransportedResources & goods) != 0
                        && CanPull(em, prefab, trailer)
                        && ServiceFleets.IsAvailable(em, trailer))
                    {
                        max = back.m_CargoCapacity;
                    }
                }
            }

            return max;
        }

        /// <summary>
        /// Names of the goods, separated by ", ". The game's enum has no [Flags], so two goods at once (a truck that
        /// brings one and takes another back) would only show as a number.
        /// </summary>
        public static string GoodsNames(Resource goods)
        {
            var names = new List<string>();
            for (int i = 0; i < 64; i++)
            {
                var one = (Resource)(1UL << i);
                if ((goods & one) != 0)
                {
                    names.Add(one.ToString());
                }
            }

            return string.Join(", ", names);
        }

        public static bool CanPull(EntityManager em, Entity tractor, Entity trailer)
        {
            return em.TryGetComponent(tractor, out CarTractorData front)
                && em.TryGetComponent(trailer, out CarTrailerData back)
                && front.m_TrailerType == back.m_TrailerType
                && (front.m_FixedTrailer == Entity.Null || front.m_FixedTrailer == trailer)
                && (back.m_FixedTractor == Entity.Null || back.m_FixedTractor == tractor);
        }
    }
}
