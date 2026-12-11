using Carrier.Behavior.Mission_Controller;
using Carrier.Helper;
using Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace Carrier.Behavior {
    public class CarrierCampaignBehavior : CampaignBehaviorBase {
        private CarrierConfig _config;
        private CharacterObject _flagCarrier;
        private CharacterObject FlagCarrier {
            get {
                if(_flagCarrier== null)
                    _flagCarrier = Game.Current.ObjectManager.GetObject<CharacterObject>("standard_banner_carrier");
                return _flagCarrier;
            }
            set {
                _flagCarrier = value;
            } 
        }

        // Get config
        public CarrierCampaignBehavior(CarrierConfig config) {
            _config = config;
            
        }

        public override void RegisterEvents() {
            CampaignEvents.OnPrisonerTakenEvent.AddNonSerializedListener(this, new Action<FlattenedTroopRoster>(OnPrisonerTaken));
            CampaignEvents.OnMissionStartedEvent.AddNonSerializedListener(this, new Action<IMission>(this.OnMissionStarted));
            if( _config.USE_REAL_TROOP_SYSTEM) {
                CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, new Action<CampaignGameStarter>(this.OnSessionLaunched));
                CampaignEvents.AfterSettlementEntered.AddNonSerializedListener(this, new Action<MobileParty, Settlement, Hero>(this.AfterSettlementEntered));
            } else {
                CampaignEvents.OnGameLoadFinishedEvent.AddNonSerializedListener(this, new Action(this.OnGameLoadFinished)); 
            }
        }

        private void OnGameLoadFinished()
        {
            // Clean up if we don't want to use troop system.
            try {
                foreach(MobileParty party in Campaign.Current.MobileParties) {
                    if(party.MemberRoster.Contains(FlagCarrier)) {
                        int count = party.MemberRoster.GetTroopCount(FlagCarrier);
                        party.MemberRoster.RemoveTroop(FlagCarrier, count);
                    }
                    if (party.PrisonRoster.Contains(FlagCarrier)) {
                        int count = party.PrisonRoster.GetTroopCount(FlagCarrier);
                        party.PrisonRoster.RemoveTroop(FlagCarrier, count);
                    }
                }
            } catch (Exception) {

            }
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            this.AddGameMenus(starter);
        }

        private void AfterSettlementEntered(MobileParty party, Settlement settlement, Hero hero) {
            if (party == null || settlement == null || hero == null || party.IsCaravan || party.IsBandit || party.IsBanditBossParty || party.IsMilitia || party.LeaderHero == null) return;
            if (party.LeaderHero.MapFaction != null && !party.LeaderHero.MapFaction.IsKingdomFaction) return;
            if (party.IsMainParty) return;
            if (!settlement.IsCastle && !settlement.IsTown) return;
            if (FlagCarrier == null) return;
            int reqCount = CalculateHowManyRequired(party);
            if (reqCount < 0) {
                int toAdd = System.Math.Min(-reqCount, party.Party.PartySizeLimit - party.Party.NumberOfAllMembers);
                if (toAdd <= 0 || hero.Gold < toAdd * _config.CARRIER_TROOP_COST) return;
                party.MemberRoster.AddToCounts(FlagCarrier, toAdd);
                GiveGoldAction.ApplyBetweenCharacters(hero, null, toAdd * (int)_config.CARRIER_TROOP_COST);
            } else if (reqCount > 0) {
                int toRemove = System.Math.Min(reqCount, party.MemberRoster.GetTroopCount(FlagCarrier));
                if (toRemove <= 0) return;
                party.MemberRoster.RemoveTroop(FlagCarrier, toRemove);
                GiveGoldAction.ApplyBetweenCharacters(null, hero, toRemove * (int)_config.CARRIER_TROOP_COST);
            }
        }

        private void OnPrisonerTaken(FlattenedTroopRoster fTroop) {
            // Remove carriers if they somehow end up in prisoner list - they are not actually "soldiers"
            List<FlattenedTroopRosterElement> troopList = fTroop.ToList();
            foreach (FlattenedTroopRosterElement troop in troopList) {
                if(troop.Troop.StringId.Contains("banner_carrier")) {
                    fTroop.Remove(troop.Descriptor);
                }
            }
        }

        // Hook-up the MissionStarted for adding our own behavior
        public void OnMissionStarted(IMission mission) {
            try {
                Mission currrentMission = (Mission)mission;
                if (currrentMission == null || currrentMission.CombatType != Mission.MissionCombatType.Combat) return;
                if (PlayerEncounter.EncounteredBattle == null) return;
                currrentMission.AddMissionBehavior((MissionBehavior)new CarrierMissionController(_config));
                if( _config.USE_UNIT_ORDER_RELAY_SOUNDS)
                currrentMission.AddMissionBehavior((MissionBehavior)new SoldierResponseController(_config));
            } catch { }
        }

        protected void AddGameMenus(CampaignGameStarter campaignGameSystemStarter)
        {
            campaignGameSystemStarter.AddGameMenuOption("castle", "recruit_banner_carrier_mercenaries", "{=NwO0CVzn}Recruit {MEN_COUNT} {MERCENARY_NAME} ({TOTAL_AMOUNT}{GOLD_ICON})", new GameMenuOption.OnConditionDelegate(this.game_menu_castle_recruit_banner_carrier_on_condition), new GameMenuOption.OnConsequenceDelegate(this.game_menu_castle_recruit_banner_carrier_on_consequence), false, 2, false);
        }

        private void game_menu_castle_recruit_banner_carrier_on_consequence(MenuCallbackArgs args)
        {
            int countRequired = GetRecruitableCarrierCount();
            if (FlagCarrier == null || countRequired <= 0) return;
            MobileParty.MainParty.MemberRoster.AddToCounts(FlagCarrier, countRequired, false, 0, 0, true, -1);
            GiveGoldAction.ApplyBetweenCharacters((Hero)null, Hero.MainHero, -(countRequired * (int)_config.CARRIER_TROOP_COST), false);
            GameMenu.SwitchToMenu("castle");
        }

        private bool game_menu_castle_recruit_banner_carrier_on_condition(MenuCallbackArgs args)
        {
            bool canPlayerDo = true;
            if (FlagCarrier == null) return false;
            args.optionLeaveType = GameMenuOption.LeaveType.Ransom;
            int countRequired = GetRecruitableCarrierCount();
            if (countRequired <= 0) return false;
            float cost = countRequired * _config.CARRIER_TROOP_COST;
            MBTextManager.SetTextVariable("MEN_COUNT", countRequired);
            MBTextManager.SetTextVariable("MERCENARY_NAME", FlagCarrier.Name, false);
            MBTextManager.SetTextVariable("TOTAL_AMOUNT", countRequired * _config.CARRIER_TROOP_COST);

            if (Hero.MainHero.Gold < cost)
            {
                canPlayerDo = false;
            }

            TextObject disabledText = new TextObject("{=m6uSOtE4}You don't have enough money.");
            if (canPlayerDo)
            {
                int requiredCount = this.CalculateHowManyRequired(MobileParty.MainParty);
                int freeSlots = MobileParty.MainParty.Party.PartySizeLimit - MobileParty.MainParty.Party.NumberOfAllMembers;
                if (requiredCount >= 0 || freeSlots < countRequired)
                {
                    canPlayerDo = false;
                    disabledText = new TextObject("{=FVEvjlis}Party Size Limit Exceeded");
                }
            }

            return MenuHelper.SetOptionProperties(args, true, canPlayerDo, disabledText);
        }


        private int GetRecruitableCarrierCount()
        {
            if (MobileParty.MainParty == null) return 0;
            int required = -CalculateHowManyRequired(MobileParty.MainParty);
            int freeSlots = MobileParty.MainParty.Party.PartySizeLimit - MobileParty.MainParty.Party.NumberOfAllMembers;
            return System.Math.Max(0, System.Math.Min(2, System.Math.Min(required, freeSlots)));
        }

        private int CalculateHowManyRequired(MobileParty party)
        {
            int currentCount = 0;
            if (party.MemberRoster.Contains(FlagCarrier))
            {
                currentCount = party.MemberRoster.GetTroopCount(FlagCarrier);
            }
            Dictionary<FormationClass, int> formationCounts = new Dictionary<FormationClass, int>();
            foreach (TroopRosterElement element in party.MemberRoster.GetTroopRoster())
            {
                if (element.Character == FlagCarrier || element.Number <= 0) continue;
                FormationClass formation = element.Character.DefaultFormationClass;
                int existing;
                if (formationCounts.TryGetValue(formation, out existing)) formationCounts[formation] = existing + element.Number;
                else formationCounts.Add(formation, element.Number);
            }
            foreach (KeyValuePair<FormationClass, int> keyValue in formationCounts)
            {
                float reqLimitPerFormation = CarrierHelper.MapFormationToConfigCount(keyValue.Key, _config);
                currentCount -= (int)(keyValue.Value / reqLimitPerFormation);
            }
            return currentCount;
        }

        // We really don't need to save anything 
        public override void SyncData(IDataStore dataStore) { }
    }

    
}
