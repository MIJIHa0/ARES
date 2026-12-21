using UnityEngine;
using EpochOfWar.Core;

namespace EpochOfWar.Combat
{
    public partial class FerryDirector
    {
        static readonly string[] Goals={
            "追上信使|Catch the courier","登上矮台|Land on the low deck","跳过断层，登上高台|Jump to the high deck",
            "穿过薄木板，在下方落地|Drop through the thin deck","在旗边接过军令|Take the dispatch by the flag",
            "用连段末击打中木箱|Land the final combo hit","跳劈吊靶|Hit the suspended crate in the air",
            "避开矛兵前刺，趁收招冲刺反击|Bait the thrust, evade and dash into the opening",
            "用百夫长重矛远刺木箱|Hit the crate from range with the pilum",
            "从左侧试探盾牌|Test the shield from the left","绕到右侧，向左背击|Move behind the shield and strike left",
            "平射前方木箱|Shoot the crate straight ahead","回到身后箭篓补箭|Refill at the quiver behind you",
            "瞄准高处吊锅|Aim at the hanging cauldron","点燃渡口雕像|Light the statue","再次交互，查看庇护所|Inspect the sanctuary",
            "射断对岸白绳|Shoot the white rope","走过吊桥|Cross the bridge","打木箱积攒战意，再止伤|Build fervor at the crate and heal",
            "向右呼叫战船齐射|Call a volley on the eastern target","到营地药箱使用止血膏|Use salve at the camp chest",
            "向右前往终试，旗前可整备|Head east for the trial or rest at the flag","点亮对岸烽火|Light the far beacon","行军桌|Campaign table"
        };
        static readonly string[] Keys={
            "D  /  →","Space  ↑","D  +  Space   ·   长按 / Hold","S  /  ↓","F","J   ›   J   ›   J",
            "Space  +  J","A  ←    ·    Shift / K  →","Tab  × 2    ·    J    (2.5–4 m)","J","D  →    ·    A  +  J",
            "U","A  ←    ·    F","按住右键瞄准，松开发射|Hold RMB to aim, release to shoot","F","F","U  /  RMB","D  →",
            "J   × 3    ·    Q","J   × 3    ·    E  →","1","F   /   D  →","清守军、击败精英、射白绳、到火盆按 F|Defeat guards and elite, shoot rope, press F at beacon",""
        };
        string L(string s)
        {
            int i=s.IndexOf('|');
            return i<0?s:LocalizationService.IsEnglish?s.Substring(i+1):s.Substring(0,i);
        }
        static readonly Color Ink=new Color(.045f,.07f,.105f,.96f), Gold=new Color(1,.8f,.46f);
        GUIStyle style;
        void Box(float x,float y,float w,float h,Color c)
        {
            GUI.color=c; GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture); GUI.color=Color.white;
        }
        void Label(float x,float y,float w,float h,string text,int size=20,bool gold=false)
        {
            style.fontSize=size;
            style.normal.textColor=gold?Gold:Color.white;
            GUI.Label(new Rect(x,y,w,h),text,style);
        }
        float row;
        bool Button(string text)
        {
            float y=row; row+=48;
            var rect=new Rect(390,y,500,42);
            Box(390,y,500,42,rect.Contains(Event.current.mousePosition)?new Color(.54f,.29f,.12f):new Color(.21f,.25f,.29f));
            Label(390,y,500,42,L(text),20);
            return GUI.Button(rect,GUIContent.none,GUIStyle.none);
        }
        void Panel(string title,string subtitle)
        {
            Box(0,0,1280,720,new Color(0,0,0,.48f));
            Box(260,54,760,612,Ink); Box(260,54,760,3,Gold);
            Label(280,75,720,54,L(title),32,true);
            Label(300,127,680,92,L(subtitle),19);
            row=230;
        }
        void Roll() { if(p.Roll()) p.Save(); }
        bool shopClosed,preview;
        void Table()
        {
            Panel("行军桌   /   演练路线|Campaign table   /   Practice route",
                L("收益仅供训练|Training only")+"     "+p.gold+" G     "+L("硝烟|Smoke")+" "+p.smoke+"/6     "+L("重矛|Pilum")+" +"+p.upgraded+
                "\n"+L("路线|Route")+"   0   →   1   →   2   →   3   →   5      "+L("当前位置|Position")+"  "+(p.roll==4?5:p.roll));
            if (p.finished)
            {
                Label(350,215,580,52,L("军令送达  ·  主路完成|Dispatch delivered  ·  Route complete"),24,true);
                row=286;
                if (Button("返回原入口|Return to entry")) Exit();
                if (Button("回营补练|Return to camp")) Revisit(21);
                if (Button("重练终试|Repeat final trial")) Revisit(22);
                if (Button("返回主菜单|Main menu")) Exit(true);
                return;
            }
            if (p.preference<0)
            {
                Label(310,224,660,54,L("选择优先造访的地点。正式战役只改变分布。|Choose a first stop. Campaign preferences only change the odds."),18,true);
                row=292;
                string[] choices={"铁匠|Smith","行商|Trader","事件|Event"};
                for (int i=0;i<3;i++) if (Button(choices[i])) { p.preference=i; p.Save(); }
            }
            else if (p.upgraded>0 && !p.checkedGear)
            {
                if (Button("查看配装   /   百夫长重矛 +1|Inspect loadout   /   Pilum +1")) {p.checkedGear=true;p.Save();}
            }
            else if (shopClosed)
            {
                if (Button("重新进入当前节点|Reopen this stop")) shopClosed=false;
            }
            else if (p.resolved<p.roll)
            {
                string[] actions={"收下烽火台战利品    +120 G|Claim beacon reward    +120 G","强化重矛    −60 G|Upgrade pilum    −60 G","购买止血膏    −55 G|Buy salve    −55 G","征用    +70 G    +1 硝烟|Requisition    +70 G    +1 smoke"};
                if (Button(actions[p.Node+1])) {p.Resolve(true);p.Save();return;}
                if (p.Node==2 && Button("绕道    −1 硝烟|Detour    −1 smoke")) {p.Resolve();p.Save();return;}
                if (Button("暂时离开|Leave for now")) shopClosed=true;
            }
            else if (p.roll<4)
            {
                if (Button("掷训练骰   /   Space|Roll training die   /   Space")) Roll();
                Label(323,312,634,95,L("演练固定走 1、1、1、2 步。正式战役按权重随机。|Practice moves 1, 1, 1, 2 spaces. Campaign rolls are weighted."),18);
            }
            else if (!preview)
            {
                if (Button("离店并预览正式路线|Leave and preview the campaign")) preview=true;
            }
            else
            {
                Label(350,225,580,100,L("硝烟满格会触发终战。提前抵达终点也会进入终战流程。|Full smoke forces the final battle. Reaching the destination early also starts the finale."),21);
                row=350;
                if (Button("完成主路|Finish training")) { p.finished=true;p.Mark();p.Save(); }
            }
        }
        void Revisit(int step)
        {
            p.step=step;p.beacon=false;p.arrows=0;p.assisted=p.helpedFinal=false;Retry();
        }
        void OnGUI()
        {
            if (leaving || !hero) return;
            GUI.matrix=Matrix4x4.Scale(new Vector3(Screen.width/1280f,Screen.height/720f,1));
            style=new GUIStyle(GUI.skin.label){font=GameTypography.PixelFont,alignment=TextAnchor.MiddleCenter,wordWrap=true};
            if (page==Page.Invalid)
            {
                Panel("烽火渡口|Beacon Ferry","请启用 100 HP Preview 或使用 Windows Trial。|Enable 100 HP Preview or launch Windows Trial.");
                if (Button("返回|Return")) Exit();
                return;
            }
            if (p==null) return;
            if (page==Page.Play) { DrawField(); return; }
            if (page==Page.Table) {Table();return;}
            if (page==Page.Resume)
            {
                Panel("烽火渡口|Beacon Ferry",Goals[Step]);
                if (Button("继续训练|Resume training")) Begin();
                if (Button("从头练习（重置训练进度）|Restart training (reset progress)")) {p=new FerryProgress();Begin();}
                if (Button("返回原入口|Return")) Exit();
            }
            else if (page==Page.Help)
            {
                Panel("操作手册|Controls","A D   ← →     Space / W   ↑     S   ↓     J   ⚔     Shift / K   »     Tab\nU   →     RMB   ◎     F   ◇     1 / 2     Q E R C V     F8   中 / EN");
                Label(315,216,650,152,L("J 近战   Shift / K 冲刺攻击   Tab 换武器   U 平射\n右键瞄准   F 交互   1 / 2 道具\nQ 止伤   E 齐射   R 淬火   C 断阵   V 战谕|J melee   Shift / K dash strike   Tab swap   U shoot\nRMB aim   F interact   1 / 2 items\nQ heal   E volley   R enchant   C linebreaker   V edict"),20);
                row=405;
                if (Button("返回|Back")) SetPage(back);
            }
            else if (page==Page.Journal)
            {
                Panel("练习册|Practice record","未接入   /   S6、S7 军械与首领、遗物对照、进阶地图|Unavailable   /   S6–7 siege, bosses, relic comparisons and advanced map");
                for(int i=0;i<24;i++)
                {
                    int x=278+i/12*370,y=220+i%12*30;
                    string grade=(p.independent&(1<<i))!=0?"✓":(p.guided&(1<<i))!=0?"◇":"–";
                    Label(x,y,355,30,grade+" "+L(Goals[i]),13);
                }
                row=598;
                if (Button("返回   ✓ 独立   ◇ 辅助   – 未练|Back   ✓ solo   ◇ assisted   – pending")) SetPage(back);
            }
            else if (page==Page.Shrine)
            {
                Panel("渡口庇护所|Sanctuary","试用装备，离开后归还|Loaned equipment stays here");
                var k=UnityEngine.InputSystem.Keyboard.current;
                if (Button("1   休整并保存|1   Rest and save") || k!=null && Event.current.type==EventType.Layout && k.digit1Key.wasPressedThisFrame) {hero.HealToFull();hero.RefillArrows();p.Save();}
                if (Button("2   切换近战|2   Cycle melee") || k!=null && Event.current.type==EventType.Layout && k.digit2Key.wasPressedThisFrame) combat.CycleMeleeWeapon();
                if (Button("3   补满战意|3   Fill fervor") || k!=null && Event.current.type==EventType.Layout && k.digit3Key.wasPressedThisFrame) hero.Fervor.SetPoints(100);
                if (Button("4   离开|4   Leave") || k!=null && Event.current.type==EventType.Layout && k.digit4Key.wasPressedThisFrame) SetPage(Page.Play);
                if (Button("5   中 / EN") || k!=null && Event.current.type==EventType.Layout && k.digit5Key.wasPressedThisFrame) LocalizationService.ToggleLanguage();
            }
            else
            {
                bool dead=page==Page.Failed, camp=page==Page.Camp;
                Panel(dead?"军令遗失|Dispatch lost":camp?"训练营|Camp":"训练暂停|Paused",Goals[Step]);
                if (!dead && Button("继续|Continue")) SetPage(Step==23?Page.Table:Page.Play);
                if (Step<23 && Button("重试本段|Retry section")) Retry();
                if (Step==22 && Button("回营补练|Return to camp")) Revisit(21);
                if (camp)
                {
                    var rack=training.Data.Weapons.weapons;
                    var w=rack[rackIndex];
                    string name=LocalizationService.IsEnglish?w.id.Substring(7).Replace('_',' '):w.nameZh;
                    if (Button(L("兵器架  |Weapon rack  ")+(rackIndex+1)+"/"+rack.Length+"    "+name+"    ›"))
                        rackIndex=(rackIndex+1)%rack.Length;
                    if (Button(tray==0?"甲盘    1 止血膏   2 火瓶   ›|Tray A    1 Salve   2 Fire flask   ›":"乙盘    1 战意酒   2 烟雾罐   ›|Tray B    1 Draught   2 Smoke   ›")) tray=1-tray;
                    if (Button("借用并试练   /   F 归还|Practice   /   F to return gear")) Drill();
                    if (Button("前往终试|Start final trial")) {SetPage(Page.Play);Place(114);Advance();}
                }
                if (Button("练习册|Practice record")) {back=page; SetPage(Page.Journal);}
                if (Button("返回原入口|Return to entry")) Exit();
                if (Button("返回主菜单|Main menu")) Exit(true);
            }
        }
        Vector2 ScreenPoint(Vector3 world)
        {
            var v=Camera.main.WorldToViewportPoint(world);
            return new Vector2(v.x*1280,(1-v.y)*720);
        }
        void DrawField()
        {
            Box(24,22,405,92,Ink); Box(40,39,220,12,new Color(.32f,.1f,.1f));
            Box(40,39,220f*hero.CurrentHp/hero.MaxHp,12,new Color(.87f,.29f,.18f));
            Box(40,58,220*hero.Fervor.Normalized,7,Gold);
            Label(268,29,150,36,hero.CurrentHp+" HP   "+hero.CurrentArrows+"/"+hero.MaxArrows,17);
            Label(30,71,392,35,(LocalizationService.IsEnglish?hero.EquippedMeleeWeaponId.Replace("wep_e1_",""):combat.CurrentMeleeWeaponName)+"    "+hero.Fervor.Points+" / 100",18,true);
            Label(950,25,300,42,"H    ·    F8    ·    Esc",18);
            foreach (var t in targets)
            {
                if (!t.isActiveAndEnabled) continue;
                var v=ScreenPoint(t.BodyBounds.max+Vector3.up*.45f);
                if (t.Warning)
                {
                    var pt=ScreenPoint(new Vector3(t.Aim,0));
                    Box(pt.x-48,pt.y-6,96,6,Gold); Label(pt.x-25,pt.y-67,50,60,"!",38,true);
                }
                if (t.id>=24 && t.id<=26)
                {
                    Box(v.x-55,v.y,58,5,Ink); Box(v.x-55,v.y,58f*t.CurrentHp/t.MaxHp,5,Gold);
                }
                else if (Step<22 && (t.id==Step || Step==10 && t.id==9))
                    Label(v.x-55,v.y-38,60,38,t.Counter?"⚔":"▼",26,true);
            }
            if (signal>0)
            {
                Panel("烽火已燃  ·  战船回应|Signal received","HP "+hero.CurrentHp+"    "+L("用箭|Arrows")+" "+p.arrows+"    +120 G");
                return;
            }
            string goal=drilling?L("试用装备   ·   R / C / V   ·   F 归还|Loaned equipment   ·   R / C / V   ·   F to return"):L(Goals[Step]);
            if (Step==22 && X>146 && T(26).isActiveAndEnabled) goal=L("守卫旗仍在，返回击败精英|The elite still guards the beacon");
            Box(308,592,664,92,Ink); Box(308,592,664,2,Gold);
            Label(315,598,650,40,goal,20,true);
            if ((Step!=22 && idle>=4) || p.assisted) Label(320,637,640,40,L(Keys[Step]),18);
            if (Step==22 && idle>=12 && !p.assisted && GUI.Button(new Rect(555,640,170,33),L("需要提示？|Need help?"),style))
            {p.assisted=p.helpedFinal=true;p.Save();}
            if (Step==19 && GUI.Button(new Rect(980,604,228,54),L("训练补给|Refill fervor"),style)) hero.Fervor.SetPoints(25);
        }
    }
}
