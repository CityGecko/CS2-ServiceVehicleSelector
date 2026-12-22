// Service Vehicle Selector evo for Cities: Skylines II
// Copyright (C) 2026 CityGecko
// Licensed under the GNU General Public License v3 or later. See LICENSE.

using System.Collections.Generic;
using Colossal.Entities;
using Game.Companies;
using Game.Economy;
using Game.Prefabs;
using Game.Simulation;
using Game.UI.InGame;
using Game.Vehicles;
using Unity.Entities;
using Ambulance = Game.Vehicles.Ambulance;
using FireEngine = Game.Vehicles.FireEngine;
using GarbageTruck = Game.Vehicles.GarbageTruck;
using Hearse = Game.Vehicles.Hearse;
using MaintenanceVehicle = Game.Vehicles.MaintenanceVehicle;
using PoliceCar = Game.Vehicles.PoliceCar;
using PostVan = Game.Vehicles.PostVan;
using Taxi = Game.Vehicles.Taxi;

namespace ServiceVehicleSelector
{
    /// <summary>Each kind has its own choice in a building. The names are used in the UI texts (KIND_...).</summary>
    public enum VehicleKind
    {
        None,
        PoliceCar,
        PoliceHelicopter,
        FireEngine,
        FireHelicopter,
        Ambulance,
        MedicalHelicopter,
        Hearse,
        GarbageTruck,
        PostVan,
        Maintenance,
        PrisonVan,
        EvacuationBus,
        Taxi,
        DeliveryTruck,
    }

    /// <summary>What a building needs from its vehicles of one kind (building and its upgrades combined).</summary>
    public struct Fleet
    {
        public VehicleKind Kind;
        public PolicePurpose Police;
        public MaintenanceType Maintenance;
        public SizeClass Size;
        public EnergyTypes Energy;

        /// <summary>Delivery trucks: goods this building sends or fetches.</summary>
        public Resource Goods;
    }

    /// <summary>Which vehicles belong to which service building. Same conditions as the game's own random choice.</summary>
    public static class ServiceFleets
    {
        /// <summary>Vehicle kinds this building sends out, including those added by its upgrades.</summary>
        public static List<Fleet> Of(EntityManager em, Entity building)
        {
            var list = new List<Fleet>();
            if (!em.TryGetComponent(building, out PrefabRef prefabRef))
            {
                return list;
            }

            Entity prefab = prefabRef.m_Prefab;
            if (em.HasComponent<Game.Buildings.PoliceStation>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out PoliceStationData police))
            {
                Add(list, police.m_PatrolCarCapacity, new Fleet { Kind = VehicleKind.PoliceCar, Police = police.m_PurposeMask });
                Add(list, police.m_PoliceHelicopterCapacity, new Fleet { Kind = VehicleKind.PoliceHelicopter, Police = police.m_PurposeMask });
            }

            if (em.HasComponent<Game.Buildings.FireStation>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out FireStationData fire))
            {
                Add(list, fire.m_FireEngineCapacity, new Fleet { Kind = VehicleKind.FireEngine });
                Add(list, fire.m_FireHelicopterCapacity, new Fleet { Kind = VehicleKind.FireHelicopter });
            }

            if (em.HasComponent<Game.Buildings.Hospital>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out HospitalData hospital))
            {
                Add(list, hospital.m_AmbulanceCapacity, new Fleet { Kind = VehicleKind.Ambulance });
                Add(list, hospital.m_MedicalHelicopterCapacity, new Fleet { Kind = VehicleKind.MedicalHelicopter });
            }

            if (em.HasComponent<Game.Buildings.DeathcareFacility>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out DeathcareFacilityData deathcare))
            {
                Add(list, deathcare.m_HearseCapacity, new Fleet { Kind = VehicleKind.Hearse });
            }

            if (em.HasComponent<Game.Buildings.GarbageFacility>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out GarbageFacilityData garbage))
            {
                Add(list, garbage.m_VehicleCapacity, new Fleet { Kind = VehicleKind.GarbageTruck });
            }

            if (em.HasComponent<Game.Buildings.PostFacility>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out PostFacilityData post))
            {
                Add(list, post.m_PostVanCapacity, new Fleet { Kind = VehicleKind.PostVan });
            }

            if (em.HasComponent<Game.Buildings.MaintenanceDepot>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out MaintenanceDepotData maintenance))
            {
                Add(list, maintenance.m_VehicleCapacity, new Fleet
                {
                    Kind = VehicleKind.Maintenance,
                    Maintenance = maintenance.m_MaintenanceType,
                    Size = maintenance.m_VehicleSizeClass,
                });
            }

            if (em.HasComponent<Game.Buildings.Prison>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out PrisonData prison))
            {
                Add(list, prison.m_PrisonVanCapacity, new Fleet { Kind = VehicleKind.PrisonVan });
            }

            if (em.HasComponent<Game.Buildings.EmergencyShelter>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out EmergencyShelterData shelter))
            {
                Add(list, shelter.m_VehicleCapacity, new Fleet { Kind = VehicleKind.EvacuationBus });
            }

            // Depots of transport lines are left out: the game has its own vehicle choice for each line.
            if (em.HasComponent<Game.Buildings.TransportDepot>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out TransportDepotData depot)
                && depot.m_TransportType == TransportType.Taxi)
            {
                Add(list, depot.m_VehicleCapacity, new Fleet { Kind = VehicleKind.Taxi, Energy = depot.m_EnergyTypes, Size = depot.m_SizeClass });
            }

            Resource goods = GoodsOf(em, building, prefab);
            if (goods != Resource.NoResource)
            {
                list.Add(new Fleet { Kind = VehicleKind.DeliveryTruck, Goods = goods });
            }

            return list;
        }

        /// <summary>Residential buildings are left out altogether, also those with a shop on the ground floor.</summary>
        public static bool IsResidential(EntityManager em, Entity building)
        {
            return em.HasComponent<Game.Buildings.ResidentialProperty>(building);
        }

        /// <summary>The company in this building if it has its own trucks. Never one in a residential building.</summary>
        public static bool TryGetCompany(EntityManager em, Entity building, out Entity company)
        {
            company = Entity.Null;
            return !IsResidential(em, building)
                && em.TryGetComponent(building, out PrefabRef prefabRef)
                && CompanyUIUtils.HasCompany(em, building, prefabRef.m_Prefab, out company)
                && company != Entity.Null
                && em.HasBuffer<OwnedVehicle>(company);
        }

        /// <summary>Type of a company for the tab: its area (the id of a game text, see AREAS in vehicle-tab.tsx) and what it makes, sells or stores.</summary>
        public static (string area, Resource product) TypeOf(EntityManager em, Entity company)
        {
            Entity prefab = em.TryGetComponent(company, out PrefabRef prefabRef) ? prefabRef.m_Prefab : Entity.Null;
            if (em.HasComponent<Game.Companies.StorageCompany>(company))
            {
                return ("Storage", em.TryGetComponent(prefab, out StorageCompanyData stored) ? stored.m_StoredResources : Resource.NoResource);
            }

            string area = em.HasComponent<CommercialCompany>(company) ? "Commercial"
                : em.HasComponent<OfficeCompany>(company) ? "Office"
                : em.HasComponent<Game.Companies.ExtractorCompany>(company) ? "Extractor"
                : "Industrial";
            return (area, em.TryGetComponent(prefab, out IndustrialProcessData process) ? process.m_Output.m_Resource : Resource.NoResource);
        }

        /// <summary>
        /// Goods transported by the trucks of this building: what its company needs and makes or a warehouse stores,
        /// garbage and mail between facilities.
        /// </summary>
        private static Resource GoodsOf(EntityManager em, Entity building, Entity prefab)
        {
            var goods = Resource.NoResource;
            if (TryGetCompany(em, building, out Entity company) && em.TryGetComponent(company, out PrefabRef companyPrefab))
            {
                if (em.TryGetComponent(companyPrefab.m_Prefab, out IndustrialProcessData process))
                {
                    goods |= process.m_Input1.m_Resource | process.m_Input2.m_Resource | process.m_Output.m_Resource;
                }

                if (em.TryGetComponent(companyPrefab.m_Prefab, out StorageCompanyData stored))
                {
                    goods |= stored.m_StoredResources;
                }
            }

            // Cargo stations and harbours.
            if (em.HasComponent<Game.Buildings.CargoTransportStation>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out TransportCompanyData transport)
                && transport.m_MaxTransports > 0
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out StorageCompanyData station))
            {
                goods |= station.m_StoredResources;
            }

            if (em.HasComponent<Game.Buildings.GarbageFacility>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out GarbageFacilityData garbage)
                && garbage.m_TransportCapacity > 0)
            {
                goods |= Resource.Garbage;
            }

            if (em.HasComponent<Game.Buildings.PostFacility>(building)
                && UpgradeUtils.TryGetCombinedComponent(em, building, prefab, out PostFacilityData post)
                && post.m_PostTruckCapacity > 0)
            {
                goods |= Resource.UnsortedMail | Resource.LocalMail | Resource.OutgoingMail;
            }

            return goods;
        }

        private static void Add(List<Fleet> list, int capacity, Fleet fleet)
        {
            if (capacity > 0)
            {
                list.Add(fleet);
            }
        }

        /// <summary>Kind of an existing vehicle, None for vehicles this mod does not touch (private cars, buses of lines ...).</summary>
        public static VehicleKind KindOf(EntityManager em, Entity vehicle)
        {
            bool helicopter = em.HasComponent<Helicopter>(vehicle);
            if (em.HasComponent<PoliceCar>(vehicle)) return helicopter ? VehicleKind.PoliceHelicopter : VehicleKind.PoliceCar;
            if (em.HasComponent<FireEngine>(vehicle)) return helicopter ? VehicleKind.FireHelicopter : VehicleKind.FireEngine;
            if (em.HasComponent<Ambulance>(vehicle)) return helicopter ? VehicleKind.MedicalHelicopter : VehicleKind.Ambulance;
            if (em.HasComponent<Hearse>(vehicle)) return VehicleKind.Hearse;
            if (em.HasComponent<GarbageTruck>(vehicle)) return VehicleKind.GarbageTruck;
            if (em.HasComponent<PostVan>(vehicle)) return VehicleKind.PostVan;
            if (em.HasComponent<MaintenanceVehicle>(vehicle)) return VehicleKind.Maintenance;
            if (em.HasComponent<Taxi>(vehicle)) return VehicleKind.Taxi;
            if (em.HasComponent<PrisonerTransport>(vehicle)) return VehicleKind.PrisonVan;
            if (em.HasComponent<EvacuatingTransport>(vehicle)) return VehicleKind.EvacuationBus;
            if (em.HasComponent<Game.Vehicles.DeliveryTruck>(vehicle)) return VehicleKind.DeliveryTruck;
            return VehicleKind.None;
        }

        /// <summary>True if this vehicle prefab can serve in the fleet.</summary>
        public static bool Fits(EntityManager em, Entity prefab, in Fleet fleet)
        {
            switch (fleet.Kind)
            {
                case VehicleKind.PoliceCar:
                case VehicleKind.PoliceHelicopter:
                    return em.TryGetComponent(prefab, out PoliceCarData police)
                        && (police.m_PurposeMask & fleet.Police) != 0
                        && IsRoadOrAir(em, prefab, fleet.Kind == VehicleKind.PoliceHelicopter);
                case VehicleKind.FireEngine:
                case VehicleKind.FireHelicopter:
                    return em.HasComponent<FireEngineData>(prefab) && IsRoadOrAir(em, prefab, fleet.Kind == VehicleKind.FireHelicopter);
                case VehicleKind.Ambulance:
                case VehicleKind.MedicalHelicopter:
                    return em.HasComponent<AmbulanceData>(prefab) && IsRoadOrAir(em, prefab, fleet.Kind == VehicleKind.MedicalHelicopter);
                case VehicleKind.Hearse:
                    return em.HasComponent<HearseData>(prefab) && IsRoadOrAir(em, prefab, air: false);
                case VehicleKind.GarbageTruck:
                    return em.HasComponent<GarbageTruckData>(prefab);
                case VehicleKind.PostVan:
                    return em.HasComponent<PostVanData>(prefab);
                case VehicleKind.Maintenance:
                    return em.TryGetComponent(prefab, out MaintenanceVehicleData maintenance)
                        && (maintenance.m_MaintenanceType & fleet.Maintenance) != 0
                        && em.TryGetComponent(prefab, out CarData truck)
                        && truck.m_SizeClass == fleet.Size;
                case VehicleKind.PrisonVan:
                    return IsBus(em, prefab, PublicTransportPurpose.PrisonerTransport);
                case VehicleKind.EvacuationBus:
                    return IsBus(em, prefab, PublicTransportPurpose.Evacuation);
                case VehicleKind.Taxi:
                    return em.HasComponent<TaxiData>(prefab)
                        && em.TryGetComponent(prefab, out CarData taxi)
                        && (taxi.m_EnergyType == EnergyTypes.None || (taxi.m_EnergyType & fleet.Energy) != 0)
                        && taxi.m_SizeClass == fleet.Size;
                case VehicleKind.DeliveryTruck:
                    return Trucks.CarriesAny(em, prefab, fleet.Goods);
                default:
                    return false;
            }
        }

        private static bool IsRoadOrAir(EntityManager em, Entity prefab, bool air)
        {
            return air ? em.HasComponent<HelicopterData>(prefab) : em.HasComponent<CarData>(prefab);
        }

        // The game asks for exactly these vehicles in PrisonAISystem and EmergencyShelterAISystem.
        private static bool IsBus(EntityManager em, Entity prefab, PublicTransportPurpose purpose)
        {
            return em.TryGetComponent(prefab, out PublicTransportVehicleData data)
                && (data.m_PurposeMask & purpose) != 0
                && em.TryGetComponent(prefab, out CarData car)
                && car.m_SizeClass == SizeClass.Large;
        }

        /// <summary>
        /// Unlocked and allowed in this city. Vehicles of another theme (European, North American) are allowed, as in the
        /// game's vehicle choice of transport lines. Vehicles switched off in AVO evo are not.
        /// </summary>
        /// <param name="onlyTheme">Set: only vehicles of this theme, as in the game's own random choice.</param>
        public static bool IsAvailable(EntityManager em, Entity prefab, Entity onlyTheme = default)
        {
            if (em.HasEnabledComponent<Locked>(prefab))
            {
                return false;
            }

            if (!em.TryGetBuffer(prefab, true, out DynamicBuffer<ObjectRequirementElement> requirements))
            {
                return true;
            }

            // One requirement of each group must be met (VehicleSelectRequirementData.CheckRequirements with ignoreTheme).
            int group = -1;
            bool met = true;
            for (int i = 0; i < requirements.Length; i++)
            {
                ObjectRequirementElement requirement = requirements[i];
                if (requirement.m_Group != group)
                {
                    if (!met)
                    {
                        return false;
                    }

                    group = requirement.m_Group;
                    met = false;
                }

                met |= requirement.m_Requirement != Entity.Null
                    && (onlyTheme == Entity.Null ? em.HasComponent<ThemeData>(requirement.m_Requirement) : requirement.m_Requirement == onlyTheme);
            }

            return met;
        }
    }
}
