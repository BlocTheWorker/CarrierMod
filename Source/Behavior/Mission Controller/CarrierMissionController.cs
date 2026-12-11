using Carrier.Helper;
using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.DotNet;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace Carrier.Behavior
{
    public class CarrierMissionController : MissionLogic
    {
        /// <summary>
        /// Simple struct to keep BattleSide - PartyBase relation. We need PartyBase for BattleCombatant ( AgentOrigin )
        /// </summary>
        struct SideAndParty
        {
            public BattleSideEnum Side;
            public PartyBase PartyBase;
        }

        private const float OCCASIONAL_TICK = 5;
        private bool _isAnyBannermenReachedWalls = false, _didSomehowCausedError = false;
        private readonly HashSet<Team> _processedTeams = new HashSet<Team>();
        private List<SideAndParty> _bannerParties;
        private Dictionary<Agent, GameEntity> _bannerBearersAndObject;
        private CarrierConfig _config;
        private float _lastTick;
        private Vec3 _randomWind;
        private bool _deployed;
        private bool IsVexLoaded;
        private float cheerAnimateCounter;
        private const int MAX_CHEER_TIME = 20;
        private readonly List<ItemObject> _possibleBanners = new List<ItemObject>();

        private List<ActionIndexCache> _possibleTauntActions = new List<ActionIndexCache>();
        private List<ActionIndexCache> _possibleTauntActionsWShield = new List<ActionIndexCache>();

        public CarrierMissionController(CarrierConfig config)
        {
            _config = config;
            processActionIndexCache();
        }


        private void processActionIndexCache()
        {
            string[] taunts = new string[] { "10", "11", "12", "13", "14", "15", "16", "17", "18", "19", "25", "29", "30", "31" };
            foreach (var t in taunts)
            {
                string action = "act_taunt_" + t;
                ActionIndexCache aic = ActionIndexCache.Create(action);
                _possibleTauntActions.Add(aic);
            }
            string[] tauntsShield = new string[] { "08", "09" };
            _possibleTauntActionsWShield.AddRange(_possibleTauntActions.ToArray());
            foreach (var t in tauntsShield)
            {
                string action = "act_taunt_" + t;
                ActionIndexCache aic = ActionIndexCache.Create(action);
                _possibleTauntActionsWShield.Add(aic);
            }
        }

        /*
        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            base.OnAgentBuild(agent, banner);

            if (!agent.IsHuman) return;

            for (int i = (int)EquipmentIndex.WeaponItemBeginSlot; i < (int)EquipmentIndex.NonWeaponItemBeginSlot; i++)
            {
                if (!agent.HasWeapon()) break;
                if (agent.Equipment == null || agent.Equipment[i].Item == null) continue;

                if(agent.Equipment[EquipmentIndex.Weapon2].Item != null && agent.Equipment[EquipmentIndex.Weapon2].Item.Type  == ItemObject.ItemTypeEnum.Polearm) {
                    TaleWorlds.MountAndBlade.View.BannerVisualExtensions.GetTableauTextureSmall(agent.Team.Banner, (t) => {
                        GameEntity ent = agent.GetWeaponEntityFromEquipmentSlot(EquipmentIndex.Weapon2);
                        MetaMesh meta = ent.GetMetaMesh(0);
                        Material mat = Material.GetDefaultTableauSampleMaterial(true);
                        mat.SetTexture(Material.MBTextureType.DiffuseMap2, t);
                        if (meta == null) return;
                        MetaMesh newMeta = meta.CreateCopy();
                        newMeta.SetMaterial(mat);
                        ent.ChangeMetaMeshOrRemoveItIfNotExists(meta, newMeta);
                    });
                }
            }
        }
        */


        public override void AfterStart()
        {
            try
            {
                if (_config.ALLOW_HORNS)
                {
                    __hornCooldownExpireTime = new Dictionary<Team, float>();
                    foreach (Team t in this.Mission.Teams)
                    {
                        __hornCooldownExpireTime.Add(t, 0);
                        t.OnOrderIssued += OnOrderIssued;
                    }
                }

                var modules = Utilities.GetModulesNames();
                foreach (var module in modules)
                {
                    if (module.ToLower().Contains("vexillum"))
                    {
                        IsVexLoaded = true;
                        break;
                    }
                }

                _lastTick = Mission.Current.CurrentTime;
                _bannerParties = new List<SideAndParty>();
                _bannerBearersAndObject = new Dictionary<Agent, GameEntity>();

                CacheAvailableBannerItems();

                // Small wind effect for fun
                _randomWind = new Vec3(MBRandom.RandomFloatRanged(-3f, 3f), MBRandom.RandomFloatRanged(-3f, 3f), MBRandom.RandomFloatRanged(-1f, 1f));

                // Get all the parties involved
                List<PartyBase> partyList = PlayerEncounter.Battle.InvolvedParties.OrderByDescending(a => a.NumberOfHealthyMembers).ToList();

                MapEvent currentMapEvent = PlayerEncounter.EncounteredBattle;
                foreach (PartyBase pb in partyList)
                {
                    // Check certain conditions with respect to config file
                    if (currentMapEvent.IsRaid)
                    {
                        if (pb.Side == BattleSideEnum.Attacker && !_config.ALLOW_RAID_ATTACKER_BANNERS)
                            continue;
                        else if ((pb.Side == BattleSideEnum.Defender && !_config.ALLOW_RAID_DEFENDER_BANNERS))
                            continue;
                    }

                    if (currentMapEvent.IsSiegeAssault)
                    {
                        if (pb.Side == BattleSideEnum.Attacker && !_config.ALLOW_SIEGE_ATTACKER_BANNERS)
                            continue;
                        else if ((pb.Side == BattleSideEnum.Defender && !_config.ALLOW_SIEGE_DEFENDER_BANNERS))
                            continue;
                    }

                    if (currentMapEvent.IsHideoutBattle && !_config.ALLOW_IN_HIDEOUT)
                    {
                        continue;
                    }

                    // IF Non-Nobles are allowed and party is mobile and not bandit 
                    // OR Party has MapFaction, NOT Villager or Caravan or Bandit or Garrison
                    if (pb.MapFaction != null && pb.MobileParty != null && pb.IsMobile && !pb.MapFaction.IsBanditFaction &&
                        (_config.ALLOW_NON_NOBLES || (!pb.MobileParty.IsCaravan && !pb.MobileParty.IsVillager && !pb.MobileParty.IsGarrison)))
                    {
                        SideAndParty sp = new SideAndParty { PartyBase = pb, Side = pb.Side };
                        _bannerParties.Add(sp);

                    }
                }
            }
            catch (Exception)
            {
                // General exception catcher
                _didSomehowCausedError = true;
            }
        }


        public static readonly int MoveHornSoundIndex = SoundEvent.GetEventIdFromString("event:/ui/mission/horns/move");
        public static readonly int AttackHornSoundIndex = SoundEvent.GetEventIdFromString("event:/ui/mission/horns/attack");
        public static readonly int RetreatHornSoundIndex = SoundEvent.GetEventIdFromString("event:/ui/mission/horns/retreat");
        private Dictionary<Team, float> __hornCooldownExpireTime;
        private void OnOrderIssued(OrderType orderType, IEnumerable<Formation> appliedFormations, OrderController orderController, params object[] delegateParams)
        {
            if (appliedFormations.Count() == 0) return;
            Vec3 apprxLoc = appliedFormations.First().CurrentPosition.ToVec3();
            if (orderType == OrderType.Charge)
            {
                SoundTacticalHorn(AttackHornSoundIndex, apprxLoc, appliedFormations.First().Team);
            }
            else if (orderType == OrderType.Move)
            {
                SoundTacticalHorn(MoveHornSoundIndex, apprxLoc, appliedFormations.First().Team);
            }
            else
            {
                SoundTacticalHorn(RetreatHornSoundIndex, apprxLoc, appliedFormations.First().Team);
            }
        }

        protected void SoundTacticalHorn(int soundCode, Vec3 pos, Team t)
        {
            float currentTime = Mission.Current.CurrentTime;
            if (__hornCooldownExpireTime == null || t == null) return;
            float nextAllowed;
            if (__hornCooldownExpireTime.TryGetValue(t, out nextAllowed) && currentTime <= nextAllowed)
                return;
            __hornCooldownExpireTime[t] = currentTime + 10f;
            SoundEvent se = SoundEvent.CreateEvent(soundCode, this.Mission.Scene);
            se.PlayInPosition(pos);
        }

        private readonly List<TauntQueueItem> _tauntWaiting = new List<TauntQueueItem>();

        struct TauntQueueItem
        {
            internal float HitMe;
            internal int EnemyCount;
            internal Agent Agent;
        }


        public override void OnMissionTick(float dt)
        {
            if (cheerAnimateCounter < MAX_CHEER_TIME)
            {
                cheerAnimateCounter += dt;
            }

            if (_didSomehowCausedError) return;
            foreach (Team team in Mission.Teams)
            {
                if (_processedTeams.Contains(team) || team.ActiveAgents.Count == 0) continue;
                _processedTeams.Add(team);
                if (_config.USE_REAL_TROOP_SYSTEM)
                {
                    this.AssignAndChangeExistingBannerment(team);
                }
                else
                {
                    this.CreateCarriersForTeam(team);
                }
            }

            if (!_deployed) return;
            var time = Mission.Current.CurrentTime;
            for (int i = _tauntWaiting.Count - 1; i >= 0; i--)
            {
                TauntQueueItem queued = _tauntWaiting[i];
                if (queued.HitMe <= time)
                {
                    _tauntWaiting.RemoveAt(i);
                    if (queued.Agent != null && queued.Agent.IsActive()) MakeTaunt(queued.EnemyCount, queued.Agent);
                }
            }

            if (OCCASIONAL_TICK < time - _lastTick)
            {
                _lastTick = time;
                InternalOccasionalTick();
            }
        }


        private void ApplyBannerTextureToMesh(Mesh bannermesh, Texture bannerTexture)
        {
            if (!((NativeObject)bannermesh != (NativeObject)null))
                return;
            Material material = bannermesh.GetMaterial().CreateCopy();
            material.SetTexture(Material.MBTextureType.DiffuseMap2, bannerTexture);
            uint materialShaderFlagMask = (uint)material.GetShader().GetMaterialShaderFlagMask("use_tableau_blending");
            ulong shaderFlags = material.GetShaderFlags();
            material.SetShaderFlags(shaderFlags | (ulong)materialShaderFlagMask);
            bannermesh.SetMaterial(material);
        }

        private Agent GetRandomMountedAgent(Formation formation)
        {
            for (int attempt = 0; attempt < formation.CountOfUnits * 2; attempt++)
            {
                Agent candidate = formation.GetUnitWithIndex(MBRandom.RandomInt(formation.CountOfUnits));
                if (candidate != null && candidate.HasMount && candidate.MountAgent != null) return candidate;
            }
            for (int i = 0; i < formation.CountOfUnits; i++)
            {
                Agent candidate = formation.GetUnitWithIndex(i);
                if (candidate != null && candidate.HasMount && candidate.MountAgent != null) return candidate;
            }
            return null;
        }

        private void AssignAndChangeExistingBannerment(Team team)
        {
            Agent[] activeAgents = team.ActiveAgents.ToArray();
            MBQueue<Agent> agents = new MBQueue<Agent>();
            Equipment troopEquipment = CarrierHelper.GetBasicTroopEquipment(GetPartyBaseForTeam(team), _config);
            foreach (Agent agent in activeAgents)
            {
                if (agent.IsHuman && agent.Character.StringId == "standard_banner_carrier")
                {
                    _bannerBearersAndObject.Add(agent, null);

                    Equipment eq = new Equipment(agent.Character.Equipment);
                    if (troopEquipment != null)
                    {
                        for (int k = (int)EquipmentIndex.ArmorItemBeginSlot; k < (int)EquipmentIndex.ArmorItemEndSlot - 1; k++)
                        {
                            eq.AddEquipmentToSlotWithoutAgent((EquipmentIndex)k, troopEquipment.GetEquipmentFromSlot((EquipmentIndex)k));
                        }
                    }
                    AgentBuildData newdata = new AgentBuildData(agent.Origin);
                    eq[EquipmentIndex.ExtraWeaponSlot] = new EquipmentElement(GetBannerObject());
                    newdata.Equipment(eq);
                    agent.ResetAgentProperties();
                    agent.InitializeAgentProperties(eq, newdata);
                    agent.UpdateAgentProperties();
                    agent.WieldInitialWeapons();
                    agent.UpdateSpawnEquipmentAndRefreshVisuals(eq);
                    if (!CarrierHelper.ShouldUseTorch(_config))
                    {
                        agent.RemoveEquippedWeapon(EquipmentIndex.Weapon1);
                        if (_config.GIVE_SWORD_TO_HAND)
                        {
                            ItemObject bluntSword = Game.Current.ObjectManager.GetObject<ItemObject>("carrier_cheap_sword");
                            MissionWeapon misWep = new MissionWeapon(bluntSword, null, null);
                            agent.EquipWeaponWithNewEntity(EquipmentIndex.Weapon1, ref misWep);
                        }
                    }
                    else
                    {
                        Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(agent.Character.Race, "_settlement");
                        agent.AddPrefabComponentToBone("torch_burning_prefab", monster.MainHandItemBoneIndex);
                        Light pointLight = Light.CreatePointLight(10f);
                        pointLight.SetLightFlicker(1, 0.8f);
                        pointLight.Intensity = 70f;
                        pointLight.LightColor = new Vec3(1f, 0.68f, 0.29f, -1f);
                        GameEntity lightEntity = GameEntity.CreateEmpty(Mission.Current.Scene);
                        lightEntity.AddLight(pointLight);
                        lightEntity.SetLocalPosition(new Vec3(0.5f, 1f, 1.5f));
                        agent.AgentVisuals.AddChildEntity(lightEntity);
                        _bannerBearersAndObject[agent] = lightEntity;
                    }
                    agents.Enqueue(agent);
                }
            }

            for (int fm = 0; fm < (int)FormationClass.NumberOfAllFormations; fm++)
            {
                try
                {
                    Formation f = team.GetFormation((FormationClass)fm);
                    if (f == null) continue;
                    int count = f.CountOfUnits / (int)CarrierHelper.MapFormationToConfigCount(f.FormationIndex, _config);
                    for (int i = 0; i < count; i++)
                    {
                        if (agents.Count != 0)
                        {
                            Agent a = agents.Dequeue();
                            a.Formation = f;
                            a.TeleportToPosition(f.CurrentPosition.ToVec3());
                            if (CarrierHelper.IsFormationMounted(f))
                            {
                                try
                                {
                                    Agent randomAgent = GetRandomMountedAgent(f);
                                    if (randomAgent == null) continue;
                                    MatrixFrame globalFrame = a.Frame;
                                    ItemRosterElement itemRosterElement1 = new ItemRosterElement(randomAgent.Character.Equipment.Horse, 1);
                                    ItemRosterElement itemRosterElement2 = new ItemRosterElement(randomAgent.Character.Equipment[EquipmentIndex.HorseHarness], 1);

                                    globalFrame.rotation.OrthonormalizeAccordingToForwardAndKeepUpAsZAxis();
                                    Mission current = Mission.Current;
                                    ItemRosterElement rosterElement = itemRosterElement1;
                                    ItemRosterElement harnessRosterElement = itemRosterElement2;
                                    ref Vec3 local1 = ref globalFrame.origin;
                                    Vec2 asVec2 = globalFrame.rotation.f.AsVec2;
                                    ref Vec2 local2 = ref asVec2;
                                    a.SetRidingOrder(RidingOrder.RidingOrderEnum.Dismount);
                                    a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanRide);
                                    Agent horsie = current.SpawnMonster(rosterElement, harnessRosterElement, in local1, in local2, -1);
                                    horsie.SetAgentFlags(horsie.GetAgentFlags() | AgentFlag.Mountable);
                                    horsie.SetAgentDrivenPropertyValueFromConsole(DrivenProperty.MountDifficulty, 0);
                                    a.Mount(horsie);
                                    a.SetRidingOrder(RidingOrder.RidingOrderEnum.Mount);
                                }
                                catch (Exception)
                                {

                                }
                            }
                        }
                    }
                    if (agents.Count == 0) break;
                }
                catch
                {

                }
            }

        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            if (_didSomehowCausedError) return;
            if (agentState == AgentState.Killed || agentState == AgentState.Unconscious)
            {
                GameEntity torchEntity;
                if (_bannerBearersAndObject.TryGetValue(affectedAgent, out torchEntity))
                {
                    _bannerBearersAndObject.Remove(affectedAgent);
                    if (torchEntity != null)
                    {
                        try
                        {
                            Light light = torchEntity.GetLight();
                            if (light != null) light.Dispose();
                            torchEntity.Remove(0);
                        }
                        catch { }
                    }
                    try
                    {
                        //affectedAgent.AgentVisuals.SetClothWindToWeaponAtIndex(new Vec3(0,0,0), true, EquipmentIndex.Weapon0);
                    }
                    catch { }
                    if (CarrierHelper.IsHideout()) return;
                    MBList<Agent> agentsAround = Mission.Current.GetNearbyAllyAgents(affectedAgent.Position.AsVec2, this._config.MORALE_RADIUS, affectedAgent.Team, new MBList<Agent>());
                    foreach (Agent a in agentsAround)
                    {
                        if (!_bannerBearersAndObject.ContainsKey(a))
                            a.SetMorale(a.GetMorale() - this._config.MORALE_EFFECT);
                    }
                }
            }
        }

        public override void OnDeploymentFinished()
        {
            _deployed = true;
        }

        protected override void OnEndMission()
        {
            if (_config.ALLOW_HORNS && Mission != null)
            {
                foreach (Team team in Mission.Teams) team.OnOrderIssued -= OnOrderIssued;
            }
            _tauntWaiting.Clear();
            _processedTeams.Clear();
            _bannerBearersAndObject.Clear();
            base.OnEndMission();
        }

        /// <summary>
        /// Occasional Tick. Only gets ticked once OCCASIONAL_TICK is elapsed. Triggered by built-in OnTick
        /// </summary>
        private void InternalOccasionalTick()
        {
            if (CarrierHelper.IsHideout()) return;

            // Check all bannermen, update the agent morale around them until it hits the maximum
            var listCache = new MBList<Agent>();
            foreach (KeyValuePair<Agent, GameEntity> pair in _bannerBearersAndObject)
            {
                Agent bannerAgent = pair.Key;
                if (!bannerAgent.IsActive() || bannerAgent.Team == null || bannerAgent.Health <= 0) continue;

                if (_config.ALLOW_MORALE_BOOST_FOR_WALLS)
                {
                    if (CarrierHelper.IsSiegeAssault() && bannerAgent.Team.IsAttacker && !_isAnyBannermenReachedWalls && IsAgentStandingOnWalls(bannerAgent))
                    {
                        _isAnyBannermenReachedWalls = true;
                        if (_config.ALLOW_MORALE_BOOST_MESSAGE_FOR_WALLS)
                        {
                            if (Mission.Current.MainAgent != null &&
                                Mission.Current.MainAgent.Team != null &&
                                Mission.Current.MainAgent.Team.Side == BattleSideEnum.Attacker)
                            {
                                MBInformationManager.AddQuickInformation(new TaleWorlds.Localization.TextObject("{=BLCCliLPkWgI}Your banner has reached the walls!"), 500, bannerAgent.Character, null, "event:/alerts/report/battle_winning");
                            }
                            else
                            {
                                MBInformationManager.AddQuickInformation(new TaleWorlds.Localization.TextObject("{=BLCCOJoEzcxN}Enemy banner has reached the walls!"), 500, bannerAgent.Character, null, "event:/alerts/report/battle_losing");
                            }
                        }
                        foreach (Agent a in bannerAgent.Team.ActiveAgents)
                        {
                            a.SetMorale(100f);
                        }
                    }
                }

                MBList<Agent> agentsAround = Mission.Current.GetNearbyAllyAgents(bannerAgent.Position.AsVec2, this._config.MORALE_RADIUS, bannerAgent.Team, listCache);
                int enemyCount = 0;
                bool canUseAmbiance = _config.ALLOW_AMBIANCE_SOUNDS && Mission.Current.CurrentState == Mission.State.Continuing;
                if (canUseAmbiance) enemyCount = Mission.Current.GetNearbyEnemyAgentCount(bannerAgent.Team, bannerAgent.Position.AsVec2, 50);
                int nearbyCount = agentsAround.Count;
                foreach (Agent a in agentsAround)
                {
                    if (a.Health <= 0 || !a.IsHuman) continue;

                    float currentMorale = a.GetMorale();
                    if (currentMorale < _config.MAXIMUM_MORALE_WHILE_AROUND)
                    {
                        float newMorale = Math.Min(_config.MAXIMUM_MORALE_WHILE_AROUND, currentMorale + this._config.MORALE_EFFECT);
                        a.SetMorale(newMorale);
                    }

                    if (currentMorale > 50 && canUseAmbiance && nearbyCount > 10 && !(Mission.Current.MissionResult != null && Mission.Current.MissionResult.BattleState != BattleState.None))
                    {
                        bool alreadyQueued = false;
                        for (int i = 0; i < _tauntWaiting.Count; i++)
                        {
                            if (_tauntWaiting[i].Agent == a) { alreadyQueued = true; break; }
                        }
                        if (!alreadyQueued)
                        {
                            float fromNow = Mission.Current.CurrentTime + MBRandom.RandomInt(1, 8);
                            _tauntWaiting.Add(new TauntQueueItem { Agent = a, EnemyCount = enemyCount, HitMe = fromNow });
                        }
                    }
                }
            }
        }

        internal void MakeTaunt(int enemyCount, Agent a)
        {
            try
            {
                if (a.Health <= 0) return;

                if (_config.ALLOW_WARCRY_ANIMATION
                    && enemyCount < 3
                    && !a.IsDoingPassiveAttack
                    && !a.Velocity.IsNonZero && !(CarrierHelper.IsSiegeAssault() && a.Team.IsDefender) && !(a.Formation != null && a.Formation.PhysicalClass == FormationClass.Ranged)
                  && !(a.Formation != null && a.Formation.HasAnyMountedUnit)) // cavalry units are acting weird, disable their shouting
                {
                    if (cheerAnimateCounter < MAX_CHEER_TIME)
                    {
                        ActionIndexCache action;
                        if (a.HasShieldCached)
                        {
                            action = _possibleTauntActionsWShield.GetRandomElement();
                        }
                        else
                        {
                            action = _possibleTauntActions.GetRandomElement();
                        }
                        a.SetActionChannel(1, action);
                    }
                }
                else
                {
                    a.MakeVoice(SkinVoiceManager.VoiceType.Yell, SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction);
                }
            }
            catch { }
        }

        /// <summary>
        /// Raycasts from agent to ground, checks if ray hits any wall objects
        /// </summary>
        /// <param name="agent"></param>
        /// <returns></returns>
        private bool IsAgentStandingOnWalls(Agent agent)
        {
            try
            {
                Vec3 agentPosition = agent.Position;
                Vec3 agentDown = new Vec3(agentPosition.X, agentPosition.Y, agentPosition.Z - 5);
                float distance;
                WeakGameEntity collidedEntity;
                Mission.Current.Scene.RayCastForClosestEntityOrTerrain(agentPosition, agentDown, out distance, out collidedEntity);
                bool result = false;
                if (collidedEntity.IsValid)
                {
                    string entityName = collidedEntity.Name;
                    if (!string.IsNullOrEmpty(entityName) && (entityName.Contains("_castle_") || entityName.Contains("wall")))
                    {
                        return true;
                    }
                }
                return result;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Return PartyBase with respect to team side. This won't return 100% correct AgentOrigin. 
        /// </summary>
        /// <param name="team"></param>
        /// <returns>PartyBase for Team's Side</returns>
        private PartyBase GetPartyBaseForTeam(Team team)
        {
            SideAndParty[] tmp = _bannerParties.ToArray();
            foreach (SideAndParty sp in tmp)
            {
                if (team != null && sp.Side == team.Side)
                {
                    _bannerParties.Remove(sp);
                    return sp.PartyBase;
                }
            }
            return null;
        }

        private void CreateCarriersForTeam(Team team)
        {
            PartyBase pb = GetPartyBaseForTeam(team);
            if (pb == null || _possibleBanners.Count == 0) return;
            Equipment basicEq = CarrierHelper.GetBasicTroopEquipment(pb, _config);
            for (int fm = 0; fm < (int)FormationClass.NumberOfAllFormations; fm++)
            {
                try
                {
                    Formation f = team.GetFormation((FormationClass)fm);
                    if (f == null || f.CountOfUnits == 0) continue;
                    bool formationMounted = CarrierHelper.IsFormationMounted(f);

                    int count = f.CountOfUnits / (int)CarrierHelper.MapFormationToConfigCount(f.FormationIndex, _config);
                    if (CarrierHelper.IsHideout())
                    {
                        if (f.FormationIndex == FormationClass.Infantry && team.IsAttacker) count = 2;
                        else count = 0;
                    }
                    int spread = f.CountOfUnits / (count > 0 ? count : 1);
                    for (int i = 0; i < count; i++)
                    {
                        Agent randomAgent = formationMounted ? GetRandomMountedAgent(f) : f.GetUnitWithIndex(MBRandom.RandomInt(f.CountOfUnits));
                        if (randomAgent == null) continue;
                        CharacterObject flagCarrier = Game.Current.ObjectManager.GetObject<CharacterObject>("standard_banner_carrier");
                        AgentBuildData agentBuildData = new AgentBuildData(flagCarrier);
                        PartyAgentOrigin combatant = new PartyAgentOrigin(pb, flagCarrier);
                        agentBuildData.TroopOrigin(combatant);
                        agentBuildData.ClothingColor1(randomAgent.Origin.FactionColor);
                        agentBuildData.ClothingColor2(randomAgent.Origin.FactionColor2);
                        agentBuildData.Banner(randomAgent.Origin.Banner);
                        Equipment eq = new Equipment(flagCarrier.RandomBattleEquipment);
                        if (basicEq != null)
                        {
                            for (int k = (int)EquipmentIndex.ArmorItemBeginSlot; k < (int)EquipmentIndex.ArmorItemEndSlot - 1; k++)
                            {
                                eq.AddEquipmentToSlotWithoutAgent((EquipmentIndex)k, basicEq.GetEquipmentFromSlot((EquipmentIndex)k));
                            }
                        }
                        if (formationMounted)
                        {
                            eq.AddEquipmentToSlotWithoutAgent(EquipmentIndex.Horse, randomAgent.Character.Equipment.Horse);
                            eq.AddEquipmentToSlotWithoutAgent(EquipmentIndex.HorseHarness, randomAgent.Character.Equipment[EquipmentIndex.HorseHarness]);
                        }
                        agentBuildData.Equipment(eq);
                        agentBuildData.BannerItem(GetBannerObject());
                        agentBuildData.Formation(f);
                        agentBuildData.Team(team);
                        Vec3 newPos = new Vec3(randomAgent.Position.X + 1f, randomAgent.Position.Y, randomAgent.Position.Z);
                        int newCount = f.CountOfUnits + 1;
                        Agent agent = this.SpawnTroop(agentBuildData, team.IsPlayerTeam, f, formationMounted, newCount, (i * spread), true, true, newPos, f.Direction, null);
                        //Agent agent = Mission.Current.SpawnTroop(agentBuildData.AgentOrigin, team.IsPlayerTeam, true, true, false, false, newCount, (i * spread), true, true, false, formPos.ToVec3(), formPos.Normalized(), (string)null);
                        agent.FadeIn();
                        _bannerBearersAndObject.Add(agent, null);
                        if (!CarrierHelper.ShouldUseTorch(_config))
                        {
                            agent.RemoveEquippedWeapon(EquipmentIndex.Weapon1);
                            if (_config.GIVE_SWORD_TO_HAND)
                            {
                                ItemObject bluntSword = Game.Current.ObjectManager.GetObject<ItemObject>("carrier_cheap_sword");
                                MissionWeapon misWep = new MissionWeapon(bluntSword, null, null);
                                agent.EquipWeaponWithNewEntity(EquipmentIndex.Weapon1, ref misWep);
                            }
                        }
                        else
                        {
                            Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(agent.Character.Race, "_settlement");
                            agent.AddPrefabComponentToBone("torch_burning_prefab", monster.MainHandItemBoneIndex);
                            Light pointLight = Light.CreatePointLight(10f);
                            pointLight.SetLightFlicker(1, 0.8f);
                            pointLight.Intensity = 70f;
                            pointLight.LightColor = new Vec3(1f, 0.68f, 0.29f, -1f);
                            GameEntity lightEntity = GameEntity.CreateEmpty(Mission.Current.Scene);
                            lightEntity.AddLight(pointLight);
                            lightEntity.SetLocalPosition(new Vec3(0.5f, 1f, 1.5f + (formationMounted ? 1 : 0)));
                            agent.AgentVisuals.AddChildEntity(lightEntity);
                            _bannerBearersAndObject[agent] = lightEntity;
                        }
                        //  MissionWeapon mw = GetActualBanner(randomAgent.Origin.Banner);
                        //  agent.EquipWeaponWithNewEntity(EquipmentIndex.Weapon3, ref mw);
                        agent.Formation = f;
                    }
                }
                catch (Exception)
                {
                }
            }
        }


        private void CacheAvailableBannerItems()
        {
            _possibleBanners.Clear();
            string[] possibleIds;
            if (IsVexLoaded)
                possibleIds = new string[11] { "Pennant_Swallowtail_1", "Pennant_Swallowtail_2", "Pennant_Swallowtail_3", "Pennant_Swallowtail_4", "Pennant_Swallowtail_5", "Pennant_Triangle_1", "Pennant_Triangle_2", "Banner_Tailed_1", "Banner_Tailed_2", "Banner_Tailed_3", "Banner_Sail" };
            else if (_config.DONT_USE_GONFALON)
                possibleIds = new string[1] { "carrier_standard_banner" };
            else
                possibleIds = new string[2] { "carrier_standard_banner", "carrier_gonfalon_banner" };

            foreach (string id in possibleIds)
            {
                ItemObject item = Game.Current.ObjectManager.GetObject<ItemObject>(id);
                if (item != null) _possibleBanners.Add(item);
            }
            if (_possibleBanners.Count == 0 && IsVexLoaded)
            {
                ItemObject fallback = Game.Current.ObjectManager.GetObject<ItemObject>("carrier_standard_banner");
                if (fallback != null) _possibleBanners.Add(fallback);
            }
        }

        public ItemObject GetBannerObject()
        {
            return _possibleBanners.Count > 0 ? _possibleBanners.GetRandomElement() : null;
        }

        private MissionWeapon GetActualBanner(Banner banner)
        {
            string[] possibleBanners = new string[2] { "carrier_standard_banner", "carrier_gonfalon_banner" };

            if (_config.DONT_USE_GONFALON)
            {
                possibleBanners = new string[1] { "carrier_standard_banner" };
            }

            if (IsVexLoaded)
            {
                possibleBanners = new string[11] { "Pennant_Swallowtail_1", "Pennant_Swallowtail_2", "Pennant_Swallowtail_3", "Pennant_Swallowtail_4", "Pennant_Swallowtail_5", "Pennant_Triangle_1", "Pennant_Triangle_2", "Banner_Tailed_1", "Banner_Tailed_2", "Banner_Tailed_3", "Banner_Sail" };
            }

            ItemObject bannerObject = Game.Current.ObjectManager.GetObject<ItemObject>(possibleBanners.GetRandomElement());

            MissionWeapon missionWeapon = new MissionWeapon(bannerObject, null, banner);
            return missionWeapon;
        }


        /// <summary>
        /// Modified version of original SpawnTroop method. Changed origin requirement to AgentBuildData so that we can tweak it outside of the method.
        /// </summary>
        /// <param name="agentBuildData"></param>
        /// <param name="isPlayerSide"></param>
        /// <param name="hasFormation"></param>
        /// <param name="spawnWithHorse"></param>
        /// <param name="formationTroopCount"></param>
        /// <param name="formationTroopIndex"></param>
        /// <param name="isAlarmed"></param>
        /// <param name="wieldInitialWeapons"></param>
        /// <param name="initialPosition"></param>
        /// <param name="initialDirection"></param>
        /// <param name="specialActionSet"></param>
        /// <returns></returns>
        public Agent SpawnTroop(
              AgentBuildData agentBuildData,
              bool isPlayerSide,
              Formation targetFormation,
              bool spawnWithHorse,
              int formationTroopCount,
              int formationTroopIndex,
              bool isAlarmed,
              bool wieldInitialWeapons,
              Vec3? initialPosition,
              Vec2? initialDirection,
              string specialActionSet = null)
        {
            IAgentOriginBase troopOrigin = agentBuildData.AgentOrigin;
            BasicCharacterObject troop = troopOrigin.Troop;
            Team agentTeam = Mission.GetAgentTeam(troopOrigin, isPlayerSide);
            if (troop.IsPlayerCharacter)
                spawnWithHorse = true;
            AgentBuildData agentBuildData1 = agentBuildData;
            if (initialPosition.HasValue)
            {
                AgentBuildData agentBuildData2 = agentBuildData1;
                Vec3 vec3 = initialPosition.Value;
                ref Vec3 local1 = ref vec3;
                agentBuildData2.InitialPosition(in local1);
                AgentBuildData agentBuildData3 = agentBuildData1;
                Vec2 vec2 = initialDirection.Value;
                ref Vec2 local2 = ref vec2;
                agentBuildData3.InitialDirection(in local2);
            }
            else if (troop.IsHero && troopOrigin != null && (troopOrigin.BattleCombatant != null && troop == troopOrigin.BattleCombatant.General) && Mission.Current.GetFormationSpawnClass(agentTeam, FormationClass.NumberOfRegularFormations, false) == FormationClass.NumberOfRegularFormations)
            {
                WorldPosition spawnPosition;
                Vec2 direction;
                Mission.Current.GetFormationSpawnFrame(agentTeam, FormationClass.NumberOfRegularFormations, false, out spawnPosition, out direction);
                AgentBuildData agentBuildData2 = agentBuildData1;
                Vec3 groundVec3 = spawnPosition.GetGroundVec3();
                ref Vec3 local = ref groundVec3;
                agentBuildData2.InitialPosition(in local).InitialDirection(in direction);
            }
            else if (targetFormation == null)
            {
                WorldPosition spawnPosition;
                Vec2 direction;
                Mission.Current.GetFormationSpawnFrame(agentTeam, FormationClass.NumberOfAllFormations, false, out spawnPosition, out direction);
                AgentBuildData agentBuildData2 = agentBuildData1;
                Vec3 groundVec3 = spawnPosition.GetGroundVec3();
                ref Vec3 local = ref groundVec3;
                agentBuildData2.InitialPosition(in local).InitialDirection(in direction);
            }
            if (spawnWithHorse)
                agentBuildData1.MountKey(MountCreationKey.GetRandomMountKeyString(troop.Equipment[EquipmentIndex.ArmorItemEndSlot].Item, troop.GetMountKeySeed()));
            if (targetFormation != null)
            {
                agentBuildData1.Formation(targetFormation);
                agentBuildData1.FormationTroopSpawnCount(formationTroopCount).FormationTroopSpawnIndex(formationTroopIndex);
            }
            if (isPlayerSide && troop == Game.Current.PlayerTroop)
                agentBuildData1.Controller(AgentControllerType.Player);
            Agent agent = Mission.Current.SpawnAgent(agentBuildData1, false);
            if (agent.Character.IsHero)
                agent.SetAgentFlags(agent.GetAgentFlags() | AgentFlag.IsUnique);
            if (agent.IsAIControlled & isAlarmed)
                agent.SetWatchState(Agent.WatchState.Alarmed);
            if (wieldInitialWeapons)
                agent.WieldInitialWeapons(Agent.WeaponWieldActionType.InstantAfterPickUp);
            if (!string.IsNullOrEmpty(specialActionSet))
            {
                AnimationSystemData animationSystemData = agentBuildData1.AgentMonster.FillAnimationSystemData(MBGlobals.GetActionSet(specialActionSet), agent.Character.GetStepSize(), false);
                agent.SetActionSet(ref animationSystemData);
            }
            return agent;
        }

        [TaleWorlds.Library.CommandLineFunctionality.CommandLineArgumentFunction("check_anim", "carrier")]
        public static string AddPointToHorseBonding(List<string> strings)
        {
            try
            {
                var a = Mission.Current.MainAgent;
                string anim_name = CampaignCheats.ConcatenateString(strings);
                a.SetActionChannel(1, ActionIndexCache.Create(anim_name));
                return "Done.";
            }
            catch
            {
                return "Something rando happened. Let me know wtf happened";
            }
        }
    }
}
