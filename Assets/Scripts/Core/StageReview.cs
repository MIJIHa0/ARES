using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EpochOfWar.Core
{
    public static class CampaignShell
    {
        public static bool Started,Paused;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){Started=Paused=false;}
    }
    public static class StageReview
    {
        public static string Stage { get; private set; }
#if ARES_BALANCE_TRIAL && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Prepare()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-ares-stage");
            if (index < 0 || index+1 >= args.Length) return;
            string name = args[index+1];
            if (name != "Era3_TheodosianWalls" && name != "Era3_GoldenHorn" && name != "Era3_Boss_StRomanus" && name != "Era4_Boss_Waterloo" &&
                name != "Era4_LaHayeSainte" && name != "Era4_IronBridgeTrench") return;
            Stage = name;
            var service = new RunStateService(null, Path.Combine(Application.persistentDataPath, "review_"+Stage+".json"));
            if(Array.IndexOf(args,"-ares-reset")<0 && service.TryLoad() && service.FieldActive && service.State.fieldScene==name){
                RunStateService.SetActiveForTests(service);return;
            }
            service.StartNewCampaign(789);
            int era = name.StartsWith("Era3") ? 3 : 4;
            for (int i=1;i<era;++i) service.AdvanceToNextEra();
            service.SelectEraPreference(WorldMapNodeType.Merchant);
            service.PrepareBattleEntry(name,1,name.Contains("_Boss_"));
            RunStateService.SetActiveForTests(service);
        }

#endif
    }
}
