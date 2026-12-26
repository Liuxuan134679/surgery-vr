using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        static readonly string[] CheckNames={"身份","部位","术式","局麻效果","无菌准备"};
        int readMask;
        bool secondPage;
        Transform gloveBoundary;
        public bool TimeOutConfirmed { get; private set; }
        public Vector3 GloveBoundary=>gloveBoundary.position;
        bool ReadyToConfirm=>S19Ready && DrapePlaced && ExpandedDrape && ExpandedDrape.gameObject.activeInHierarchy
            && LabelCurrent && SyringeDisposed && EffectConfirmed && TouchTested && askedPatient && !Scenario.pooling
            && !Scenario.testPain && !Scenario.patientDistress && !PatientPaused && !trainingStopped;
        public bool S27Ready=>CurrentStage==Stage.S26 && TimeOutConfirmed && readMask==31 && ReadyToConfirm && !suspendedPrep;

        void BeginTimeOut()
        {
            CurrentStage=Stage.S26;
            RevokeTimeOut();
            if(!gloveBoundary)
                gloveBoundary=Disc(fieldStand,"OuterContact",FieldTray+new Vector3(0,.006f,-.11f),.135f,Red,"外围区");
            gloveBoundary.gameObject.SetActive(true);
            ShowTimeOut();
        }

        void RevokeTimeOut()
        {
            readMask=0;
            TimeOutConfirmed=false;
            secondPage=false;
        }

        void UpdateTimeOut()
        {
            if(!BothGloved) { UpdateGloves(); return; }
            for(int i=0;i<2;i++)
            {
                if(Vector3.Distance(Side(i).palmTransform.position,GloveBoundary)>.077f) continue;
                RevokeTimeOut();
                gloved[i]=false;
                ColorHand(i,Red);
                SetGloveStation(countBench);
                gloveArea.SetPositionAndRotation(FieldTray+Vector3.up*.16f,intake.bedsideStand.rotation);
                gloveBoundary.gameObject.SetActive(false);
                ShowTimeOut();
                intake.Record("S26","X03 "+SideName(i)+"接触外围区，撤销许可并重新核查","异常");
                return;
            }
            if(!AllSignInItemsValid) { SuspendPreparation(); return; }
            if(Scenario.testPain || Scenario.patientDistress)
            {
                RevokeTimeOut();
                EffectConfirmed=askedPatient=TouchTested=false;
                gloveBoundary.gameObject.SetActive(false);
                StartWait(Stage.S25);
                StopForPatient(Scenario.patientDistress);
                return;
            }
            if(!ReadyToConfirm && (TimeOutConfirmed || readMask!=0))
            {
                RevokeTimeOut();
                ShowTimeOut();
                intake.Record("S26","准备条件改变，撤回切开前核查许可","异常");
            }
        }

        void ChooseTimeOut(int option)
        {
            if(!BothGloved) return;
            if(!ReadyToConfirm) { RevokeTimeOut(); ShowTimeOut(); return; }
            if(TimeOutConfirmed) { if(option==0) BeginExcision(); else intake.rig.ReturnToHall(); return; }
            if(option==3) { secondPage=!secondPage; ShowTimeOut(); return; }
            if(secondPage && option==2)
            {
                if(readMask!=31)
                {
                    int first=0;
                    while((readMask & (1<<first))!=0) first++;
                    if(intake.Record("S26","漏项："+CheckNames[first],"错误"))
                        intake.Notice("请先向护士读回"+CheckNames[first]+"。",true);
                    return;
                }
                if(!FinishStep("切开前团队暂停（Time Out）五项核对完成，待 S27 组装与交接")) return;
                TimeOutConfirmed=true;
                ShowTimeOut();
                return;
            }
            int index=(secondPage?3:0)+option;
            int bit=1<<index;
            if((readMask & bit)!=0) { intake.Notice("护士    「此项已核对。」"); return; }
            string[] values={intake.patientName+" "+intake.birthDate,intake.plannedSite,intake.plannedProcedure,"已测试并确认无痛","铺巾与手套已确认"};
            if(!intake.Record("S26",CheckNames[index]+" · "+values[index],"读回")) return;
            readMask|=bit;
            intake.Nurse();
            ShowTimeOut();
            intake.Notice("护士    「"+CheckNames[index]+"已核对。」");
        }

        void ShowTimeOut()
        {
            intake.Layout("S26    团队暂停",7,8,true);
            string Tag(int i)=>((readMask & (1<<i))==0?"读回":"已核")+CheckNames[i];
            if(!BothGloved)
            {
                intake.Content("切开许可已撤回","手套接触外围区，请将"+(!gloved[0]?"左手":"右手")+"伸入右侧台面的同侧蓝圈。\n补换后重新向护士读回。","无需重做之前的清点。","等待换套");
                intake.actions[0].gameObject.SetActive(false);
            }
            else if(!ReadyToConfirm)
                intake.Content("准备条件已失效","请团队复核方案、无菌准备和患者反馈。\n恢复条件后须重新读回。","切开许可已撤回。","重新检查");
            else if(TimeOutConfirmed)
                intake.Content("切开前核查已通过","护士    「五项均已核实。」\n下一步    S27 手术刀组装、核对与交接","空手前往器械台。","继续 S27","返回大厅复盘");
            else if(!secondPage)
                intake.Content("Time Out    ·    共同读回",intake.patientName+"        "+intake.birthDate+"\n部位    "+intake.plannedSite+"\n术式    "+intake.plannedProcedure,
                    "放下器械，逐项与护士核对。",Tag(0),Tag(1),Tag(2),"后两项与提交");
            else
                intake.Content("效果与准备状态","患者    有触感，无疼痛        针具    已回收\n铺巾    窗口确认        双手    已换套\n请核实所有项目后提交。","漏项或条件变更均阻止通过。",
                    Tag(3),Tag(4),"提交核查","返回前三项");
            SyncBoard("S26 切开前团队暂停",Tag(0)+" · "+Tag(1)+" · "+Tag(2),TimeOutConfirmed?"五项通过，等待组装与交接":Tag(3)+" · "+Tag(4));
        }
    }
}
