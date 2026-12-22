using System;
using UnityEngine;

namespace EpochOfWar.Core
{
    public static class GameOptions
    {
        const string Sound="ARES.MasterVolume", Display="ARES.Fullscreen";
        static int Level=>Mathf.Clamp(PlayerPrefs.GetInt(Sound,10),0,10);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Restore(){
            if(Application.isEditor)return;
            AudioListener.volume=Level*.1f;
            if(PlayerPrefs.HasKey(Display))Mode(PlayerPrefs.GetInt(Display)!=0);
        }
        static void Mode(bool full){
            if(Application.isEditor)return;
            Screen.SetResolution(full?DisplayWidth():1280,full?Screen.currentResolution.height:720,
                full?FullScreenMode.FullScreenWindow:FullScreenMode.Windowed);
        }
        static int DisplayWidth()=>Screen.currentResolution.width;
        public static void Draw(Action<int,int,string,bool> label,Action<int,int,int,string,Action> button,Action refresh,Action back){
            bool en=LocalizationService.IsEnglish;
            void Row(int column,int row,string key,string zh,string english){
                int x=column==0?-510:70,y=212-49*row;
                label(x,y,key,true);
                label(x+265,y,en?english:zh,false);
            }
            Row(0,0,"A / D","左右移动","Move left / right");
            Row(0,1,"W / Space","短按小跳，长按高跳","Tap / hold to jump");
            Row(0,2,"S / ↓","下穿单向平台","Drop through platform");
            Row(0,3,"Shift / K","冲刺，命中前闪避","Dash just before a hit");
            Row(0,4,"J / LMB","近战连击，空中跳劈","Melee / air strike");
            Row(0,5,"U / RMB","射击 / 按住右键瞄准","Shoot / hold to aim");
            Row(0,6,"Tab","切换近战武器","Switch melee weapon");
            Row(0,7,"F","雕像互动 / 操作机关","Shrine / interact");
            Row(1,0,"Q","消耗战意治疗","Heal");
            Row(1,1,"R","武器附魔","Enchant weapon");
            Row(1,2,"C","断阵","Linebreaker");
            Row(1,3,"V","战谕","Ares Edict");
            Row(1,4,"E","召唤援助齐射","Call a volley");
            Row(1,5,"1 / 2","使用道具","Use item");
            Row(1,6,"H","显示或隐藏按键栏","Toggle shortcut bar");
            Row(1,7,"Esc","暂停 / 返回","Pause / back");
            void Volume(int delta){
                int v=Mathf.Clamp(Level+delta,0,10);
                PlayerPrefs.SetInt(Sound,v);PlayerPrefs.Save();AudioListener.volume=v*.1f;refresh();
            }
            button(-505,-222,70,"-",()=>Volume(-1));
            label(-345,-222,LocalizationService.Get("pause.volume")+" "+Level*10+"%",false);
            button(-185,-222,70,"+",()=>Volume(1));
            bool full=PlayerPrefs.GetInt(Display,Screen.fullScreen?1:0)!=0;
            button(40,-222,280,full?(en?"Windowed":"切换窗口"):(en?"Fullscreen":"切换全屏"),()=>{
                PlayerPrefs.SetInt(Display,full?0:1);PlayerPrefs.Save();Mode(!full);refresh();
            });
            button(370,-222,290,en?"中文":"English",()=>LocalizationService.ToggleLanguage());
            button(0,-316,320,en?"Back":"返回",back);
        }
    }
}
