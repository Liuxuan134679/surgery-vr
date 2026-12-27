using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        ClosureScenario Plan=>intake.closure;
        bool InClosure=>CurrentStage>=Stage.S39 && CurrentStage<=Stage.S47;
        bool AtRecount=>CurrentStage==Stage.S39 || FinalCheck;
        bool routeChosen,deepRequired,deepDone;
        int inspected;
        EdgeFault currentFault;
        string closureStop;
        bool recounted;
        string Route=>deepRequired?"深层＋表层":"仅表层";
        string MaterialCode=>deepRequired?"示教线 B":"示教线 A";
        bool ClosureValid=>ExcisionAllowed && !needsRecheck && cavityChecked && SentForReview && MatchesSpecimen
            && !Case.residual && !Case.persistentBleeding && !Bleeding && !Obscured && (!Case.rinse || rinsed);
        public bool S48Ready=>FinalCheck && finalCounted && !CountBlocked && !string.IsNullOrEmpty(finalSnapshot)
            && closureStop==null && ClosureValid && AuditProblem()==null;

        void UpdateClosure()
        {
            if(intake.Busy || movingPrep)
            {
                pinchArmed=false;
                holdContact=0;
                return;
            }
            if(closureStop!=null) return;
            if(!ClosureValid)
            {
                string reason=Case.persistentBleeding || Bleeding || Obscured?"X08 视野或出血状态发生改变":
                    !MatchesSpecimen?"X09 标本交接信息已改变":"前置核查条件失效";
                if(intake.Record(StepId,reason,"异常"))
                {
                    closureStop=reason;
                    ShowClosure();
                }
                return;
            }
            if(AtRecount)
            {
                // Readback and submission also perform a synchronous comparison.
                if(Time.unscaledTime>=nextAuditCheck)
                {
                    nextAuditCheck=Time.unscaledTime+.25f;
                    CheckAudit();
                }
                return;
            }
            if(CurrentStage>=Stage.S41 && CurrentStage<=Stage.S45) UpdateStitch();
        }
        float nextAuditCheck;

        void ChooseClosure(int option)
        {
            if(intake.Busy || movingPrep) return;
            if(closureStop!=null)
            {
                if(option==1) { intake.rig.ReturnToHall(); return; }
                if(!ClosureValid) { intake.Notice("条件仍未恢复，请求指导或返回大厅。",true); return; }
                if(!intake.Record(StepId,"已停止操作并与护士重新核实条件","纠正")) return;
                closureStop=null;
                if(AtRecount)
                {
                    if(FinalCheck) finalCounted=false;
                    else countedBefore=false;
                    RestartReadback();
                }
                ShowClosure();
                return;
            }
            if(!ClosureValid) return;
            if(HandsHoldingAnything()) { intake.Notice("请先将手中的器械放回床旁台。",true); return; }
            if(AtRecount) { ChooseAudit(option); return; }
            if(CurrentStage==Stage.S40) { ChooseRoute(option); return; }
            if(CurrentStage==Stage.S46) { ChooseReview(option); return; }
            ChooseStitch(option);
        }

        void ChooseRoute(int option)
        {
            if(!countedBefore || firstSnapshot==null) return;
            if((option==1)!=deepRequired)
            {
                string what=routeChosen?"线材":"方案";
                if(intake.Record("S40",what+"与病例卡不符","错误")) intake.Notice(what+"不符，请重新比对病例卡。",true);
                return;
            }
            if(!routeChosen)
            {
                if(!intake.Record("S40","核对路线 "+Route,"读回")) return;
                routeChosen=true;
                ShowClosure();
                return;
            }
            if(!FinishStep(Route+" · "+MaterialCode)) return;
            CurrentStage=Stage.S41;
            if(!deepRequired && !SkipDeep()) { ShowClosure(); return; }
            if(deepRequired) BeginStitch(-1);
        }

        bool SkipDeep()
        {
            if(!intake.Record("S41","本例仅表层，深层演示不适用","不适用")) return false;
            BeginStitch(0);
            return true;
        }

        void BeginReview()
        {
            CurrentStage=Stage.S46;
            ActiveTool=null;
            inspected=0;
            currentFault=Plan.edgeFault;
            faultIndex=Mathf.Clamp(Plan.faultPosition,1,3)-1;
            Plan.edgeFault=EdgeFault.None;
            DisplayEdges();
            ShowClosure();
        }
        int faultIndex;

        void ChooseReview(int option)
        {
            if(option<3)
            {
                if(currentFault!=EdgeFault.None && option==faultIndex)
                {
                    string reason=currentFault==EdgeFault.Gap?"裂隙":"过紧";
                    if(!intake.Record("S46","X11 表层 "+(option+1)+" 号"+reason+"，撤销该针并保留其余针位","返工")) return;
                    currentFault=EdgeFault.None;
                    ClearStitch(skin[option]);
                    DisplayEdges();
                    BeginStitch(option);
                    return;
                }
                if((inspected & (1<<option))!=0) { intake.Notice("该段已复查。"); return; }
                if(!intake.Record("S46","表层 "+(option+1)+" 号对合与张力示教外观通过","检查")) return;
                inspected|=1<<option;
                DisplayEdges();
                ShowClosure();
                return;
            }
            if(currentFault!=EdgeFault.None || inspected!=7 || !AllStitchesValid)
            { intake.Notice("须检查所有针位，选择红色异常针位可局部返工。",true); return; }
            if(!recounted)
            {
                if(!FinishStep("三段创缘已复查，适用针位全部通过")) return;
                recounted=true;
            }
            Travel(Stage.S47,()=>{
                slotHint.SetActive(false);
                MoveSharpsBox(sharpsHome);
                handoffTray.gameObject.SetActive(trayWasActive);
                StartAudit();
            },true);
        }

        void ShowClosure()
        {
            string title=StepId+"    "+(AtRecount?"共同清点":"单手关闭示教");
            int index=(int)CurrentStage-(int)Stage.S39;
            intake.Layout(title,index<5?index:index-5,index<5?5:4,true);
            if(closureStop!=null)
                intake.Content("暂停关闭",closureStop+"\n请停止当前动作并求助。","问题未解决不能继续。","求助复核","返回大厅复盘");
            else if(AtRecount) ShowAudit();
            else if(CurrentStage==Stage.S40)
                intake.Content(routeChosen?"选择示教线材":"选择本例路线","病例卡    "+Route+"    /    "+MaterialCode+
                    "\n表层练习 3 针"+(deepRequired?"，另加深层演示 1 针。":"，深层演示不适用。"),
                    "仅为 VR 练习配置，线材使用虚构代号。",routeChosen?"示教线 A":"仅表层",routeChosen?"示教线 B":"深层＋表层");
            else if(CurrentStage==Stage.S41 && !deepRequired)
                intake.Content("深层演示不适用","保存跳过原因后继续。","本例仅表层。","重试保存");
            else if(CurrentStage==Stage.S46)
            {
                string Label(int i)=>((inspected & (1<<i))!=0?"已查":"检查")+(i+1)+" 号";
                string issue=currentFault==EdgeFault.None?"逐段核对对合与张力示教外观。":
                    "第 "+(faultIndex+1)+" 针出现"+(currentFault==EdgeFault.Gap?"裂隙":"过紧")+"提示，请选中该针返工。";
                intake.Content("创缘复查    3 / 3",issue+"\n从标记起端依次为 1、2、3 号。","其他针位的线结保留。",
                    Label(0),Label(1),Label(2),"最终清点");
            }
            else ShowStitch();
            SyncBoard(title,intake.heading.text,intake.note.text);
        }
    }
}
