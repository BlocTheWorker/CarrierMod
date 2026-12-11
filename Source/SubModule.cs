using Carrier.Behavior;
using Newtonsoft.Json.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ModuleManager;

namespace Carrier
{
    public class CarrierConfig
    {
        public float MORALE_EFFECT = 10, 
                     MORALE_RADIUS = 5, 
                     CARRIER_TROOP_COST = 10,
                     MAXIMUM_MORALE_WHILE_AROUND=40;

        public bool USE_TORCH_IN_NIGHT_BATTLE = false,
                    ALLOW_NON_NOBLES = false,
                    ALLOW_IN_HIDEOUT = false,
                    ALLOW_SIEGE_DEFENDER_BANNERS = false,
                    ALLOW_SIEGE_ATTACKER_BANNERS = true,
                    ALLOW_RAID_ATTACKER_BANNERS = true,
                    USE_TIER_BASED_BANNERMAN = true,
                    ALLOW_MORALE_BOOST_FOR_WALLS = true,
                    ALLOW_MORALE_BOOST_MESSAGE_FOR_WALLS = true,
                    ALLOW_RAID_DEFENDER_BANNERS = false,
                    USE_UNIT_ORDER_RELAY_SOUNDS = true,
                    GIVE_SWORD_TO_HAND = true,
                    ALLOW_AMBIANCE_SOUNDS = true,
                    ALLOW_WARCRY_ANIMATION = false,
                    USE_REAL_TROOP_SYSTEM = false,
                    ALLOW_HORNS = true,
                    DONT_USE_GONFALON = false;

        public int PER_INFANTRY = 5,
                   PER_CAVALRY = 5,
                   PER_ARCHER = 5,
                   PER_HEAVY_CAVALRY = 5,
                   PER_HORSE_ARCHER = 5,
                   PER_SKIRMISHER = 5,
                   PER_HEAVY_INFANTRY = 5,
                   PER_LIGHT_CAV = 2;
    }

    public class SubModule : MBSubModuleBase
    {
        private CarrierConfig config;
        protected override void OnSubModuleLoad() {
            config = new CarrierConfig();
            JObject readConfig = ReadConfig();
            FillConfig(readConfig);
        }

        private JObject ReadConfig() {
            try {
                string configPath = System.IO.Path.Combine(ModuleHelper.GetModuleFullPath("Carrier"), "Config.json");
                return JObject.Parse(System.IO.File.ReadAllText(configPath));
            } catch (System.Exception) {
                return null;
            }
        }

        private void FillConfig(JObject conf) {
            if (conf == null) return;

            ReadBool(conf, "Extra.AlsoUseTorchAtNight", ref config.USE_TORCH_IN_NIGHT_BATTLE);
            ReadBool(conf, "Extra.AllowNonNobleArmiesToCarryBanner", ref config.ALLOW_NON_NOBLES);
            ReadBool(conf, "Extra.UseTierBasedBannerman", ref config.USE_TIER_BASED_BANNERMAN);
            ReadBool(conf, "Extra.UseResponsiveUnits", ref config.USE_UNIT_ORDER_RELAY_SOUNDS);
            ReadBool(conf, "Extra.AllowSoldierAmbianceSounds", ref config.ALLOW_AMBIANCE_SOUNDS);
            ReadBool(conf, "Extra.AllowWarCryAnimation", ref config.ALLOW_WARCRY_ANIMATION);
            ReadBool(conf, "Extra.DontUseGonfalon", ref config.DONT_USE_GONFALON);
            ReadBool(conf, "Extra.AllowHorns", ref config.ALLOW_HORNS);

            ReadBool(conf, "Banner.AllowSiegeAttackers", ref config.ALLOW_SIEGE_ATTACKER_BANNERS);
            ReadBool(conf, "Banner.AllowSiegeDefenders", ref config.ALLOW_SIEGE_DEFENDER_BANNERS);
            ReadBool(conf, "Banner.AllowRaidAttackers", ref config.ALLOW_RAID_ATTACKER_BANNERS);
            ReadBool(conf, "Banner.AllowRaidDefenders", ref config.ALLOW_RAID_DEFENDER_BANNERS);
            ReadBool(conf, "Banner.AllowInHideout", ref config.ALLOW_IN_HIDEOUT);
            ReadBool(conf, "Banner.AllowMoraleBoostWhenBannermenReachWalls", ref config.ALLOW_MORALE_BOOST_FOR_WALLS);
            ReadBool(conf, "Banner.AllowBannermenReachedMessageAndSound", ref config.ALLOW_MORALE_BOOST_MESSAGE_FOR_WALLS);
            ReadBool(conf, "Banner.UseRealTroopSystem", ref config.USE_REAL_TROOP_SYSTEM);
            ReadBool(conf, "Banner.GiveSwordToHand", ref config.GIVE_SWORD_TO_HAND);

            ReadNumber(conf, "Banner.MoraleRadius", ref config.MORALE_RADIUS);
            ReadNumber(conf, "Banner.MoraleDropWhenBannermanKilled", ref config.MORALE_EFFECT);
            ReadNumber(conf, "Banner.CarrierTroopCost", ref config.CARRIER_TROOP_COST);
            ReadNumber(conf, "Banner.MaximumMoraleWhenAroundAllyBannerman", ref config.MAXIMUM_MORALE_WHILE_AROUND);
            ReadInteger(conf, "Banner.PerInfantry", ref config.PER_INFANTRY);
            ReadInteger(conf, "Banner.PerCavalry", ref config.PER_CAVALRY);
            ReadInteger(conf, "Banner.PerArcher", ref config.PER_ARCHER);
            ReadInteger(conf, "Banner.PerHorseArcher", ref config.PER_HORSE_ARCHER);
            ReadInteger(conf, "Banner.PerHeavyCavalry", ref config.PER_HEAVY_CAVALRY);
            ReadInteger(conf, "Banner.PerHeavyInfantry", ref config.PER_HEAVY_INFANTRY);
            ReadInteger(conf, "Banner.PerSkirmisher", ref config.PER_SKIRMISHER);
            ReadInteger(conf, "Banner.PerLightCavalry", ref config.PER_LIGHT_CAV);

            config.MORALE_RADIUS = System.Math.Max(1f, config.MORALE_RADIUS);
            config.MORALE_EFFECT = System.Math.Max(0f, config.MORALE_EFFECT);
            config.CARRIER_TROOP_COST = System.Math.Max(0f, config.CARRIER_TROOP_COST);
            config.MAXIMUM_MORALE_WHILE_AROUND = System.Math.Max(0f, System.Math.Min(100f, config.MAXIMUM_MORALE_WHILE_AROUND));
            config.PER_INFANTRY = System.Math.Max(1, config.PER_INFANTRY);
            config.PER_CAVALRY = System.Math.Max(1, config.PER_CAVALRY);
            config.PER_ARCHER = System.Math.Max(1, config.PER_ARCHER);
            config.PER_HORSE_ARCHER = System.Math.Max(1, config.PER_HORSE_ARCHER);
            config.PER_HEAVY_CAVALRY = System.Math.Max(1, config.PER_HEAVY_CAVALRY);
            config.PER_HEAVY_INFANTRY = System.Math.Max(1, config.PER_HEAVY_INFANTRY);
            config.PER_SKIRMISHER = System.Math.Max(1, config.PER_SKIRMISHER);
            config.PER_LIGHT_CAV = System.Math.Max(1, config.PER_LIGHT_CAV);
        }

        private static void ReadBool(JObject config, string path, ref bool target) {
            bool value;
            JToken token = config.SelectToken(path);
            if (token != null && bool.TryParse(token.ToString(), out value)) target = value;
        }

        private static void ReadNumber(JObject config, string path, ref float target) {
            float value;
            JToken token = config.SelectToken(path);
            if (token != null && float.TryParse(token.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value)) target = value;
        }

        private static void ReadInteger(JObject config, string path, ref int target) {
            int value;
            JToken token = config.SelectToken(path);
            if (token != null && int.TryParse(token.ToString(), out value)) target = value;
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject) {
            base.OnGameStart(game, gameStarterObject);
            CampaignGameStarter starter = gameStarterObject as CampaignGameStarter;
            if (starter != null) {
                starter.AddBehavior(new CarrierCampaignBehavior(config));
            }
        }
    }
}
