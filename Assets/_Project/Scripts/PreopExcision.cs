using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    [System.Serializable]
    public sealed class ExcisionScenario
    {
        [Tooltip("关闭时仅记录创腔评估，教学冲洗记为不适用。")]
        public bool rinse;
        [Tooltip("显示示教点，关闭仍可观察组织与连接。")]
        public bool guides=true;
        [Header("可选异常 · 默认关闭")]
        public bool complexCase, persistentBleeding, residual, wrongSpecimenLabel;
    }

    public sealed partial class PreopCheck
    {
        ExcisionScenario Case=>intake.excision;
        bool InExcision=>CurrentStage>=Stage.S27 && CurrentStage<=Stage.S38;
        public Grabbable ActiveTool { get; private set; }
        public int Contacts { get; private set; }
        public bool S39Ready=>CurrentStage==Stage.S38 && cavityChecked && ExcisionAllowed && !needsRecheck && SentForReview && MatchesSpecimen
            && !Case.residual && !Case.persistentBleeding && !Bleeding && !Obscured && (!Case.rinse || rinsed);
        public bool Stopped=>block!=null;
        string block;
        bool ended,toolLost,needsRecheck;
        float outsideTime;
        bool ExcisionAllowed=>!Stopped && !ended && !intake.Busy && !movingPrep && TimeOutConfirmed
            && SignInCompleted && ReadyToConfirm;
        bool HeldOperativeTool(Transform t)=>ActiveTool && ActiveTool.IsHeld() && t.IsChildOf(ActiveTool.transform);
        bool AtBedToolHome=>ActiveTool && !ActiveTool.IsHeld() && !ActiveTool.beingGrabbed && OnTray(ActiveTool);
        bool RequiresTool=>CurrentStage!=Stage.S36 && !cavityChecked;

        void SetExcisionStep(Stage next)
        {
            CurrentStage=next;
            // S28 更换刀具须重新交接，已完成的接触点和切口仍属于这一病例。
            if(next!=Stage.S28 || !patch) Contacts=0;
            holdContact=outsideTime=0;
            pinchArmed=false;
            if(next==Stage.S28 && !patch) CreatePatch();
            guard.gameObject.SetActive(next==Stage.S28 || next>=Stage.S30 && next<=Stage.S35);
            if(next==Stage.S29 || next==Stage.S37) StartGauze();
            if(next==Stage.S30)
            {
                ActiveTool=Forceps;
                Forceps.gameObject.SetActive(true);
                Put(Forceps,FieldTray+Vector3.up*.04f,Quaternion.identity);
            }
            if(next==Stage.S34)
            {
                exchangeMark.gameObject.SetActive(true);
                exchangeMark.GetComponentInChildren<UnityEngine.UI.Text>().text="标本";
            }
            if(next==Stage.S36) { PackSpecimen(); intake.Nurse(); }
            if(next==Stage.S38) guide.gameObject.SetActive(false);
            ShowExcision();
        }

        void UpdateExcision()
        {
            if(BladeSocket) BladeSocket.enabled=atCart && !LockedBlade && !intake.Busy && !movingPrep && !Stopped && !needsRecheck && BothGloved;
            if(intake.Busy || movingPrep || ended) { holdContact=0; pinchArmed=false; return; }
            if(!BothGloved) { UpdateGloves(); return; }
            if(atCart && !Stopped)
            {
                for(int i=0;i<2;i++)
                {
                    if(!InOuterZone(Side(i).palmTransform.position)) continue;
                    bool dirty=Handle.IsHeld() || Blade.IsHeld();
                    if(!BlockOperation("X03 "+SideName(i)+"手套接触外围区",dirty)) return;
                    gloved[i]=false;
                    ColorHand(i,Red);
                    SetGloveStation(countBench);
                    ShowExcision();
                    return;
                }
            }
            if(Stopped || CheckToolLoss()) return;
            if(!TimeOutConfirmed || !SignInCompleted || !ReadyToConfirm)
            {
                BlockOperation("X01 核查条件已改变，暂停并复核患者、用品及视野");
                return;
            }
            if(needsRecheck) return;
            if(CurrentStage==Stage.S27) { UpdateAssembly(); return; }
            if(CurrentStage==Stage.S28 && !AssemblyReady) { BlockOperation("X06 刀具关联失效",true); return; }
            if(CurrentStage==Stage.S31 && Case.complexCase) { BlockOperation("X07 病例超出示教范围",false,true); return; }
            if(CurrentStage==Stage.S35 && Case.residual) { BlockOperation("X07 预设残留疑点，需指导复核"); return; }
            if(CurrentStage==Stage.S36) { UpdateLabelCheck(); return; }
            if(CurrentStage==Stage.S38 && (Case.persistentBleeding || Case.residual))
            { cavityChecked=false; BlockOperation(Case.residual?"X07 创腔复查有疑点":"X08 视野再次受阻",false,Case.persistentBleeding); return; }
            if(!RequiresTool) return;
            if(CurrentStage==Stage.S29 || CurrentStage==Stage.S37 || CurrentStage==Stage.S38)
                UpdateAssessment();
            else UpdateTissue();
        }

        bool CheckToolLoss()
        {
            if(toolLost || !ActiveTool || !ActiveTool.gameObject.activeInHierarchy) return false;
            bool dirty=atCart && (InOuterZone(Handle.transform.position) || InOuterZone(Blade.transform.position));
            bool lost=atCart
                ? OffTable(Handle,countBench) || (!LockedBlade && OffTable(Blade,countBench))
                : !ActiveTool.IsHeld() && !ActiveTool.beingGrabbed && !OnTray(ActiveTool);
            outsideTime=lost?outsideTime+Time.deltaTime:0;
            if(!dirty && outsideTime<.32f && !(lost && ActiveTool.transform.position.y<FieldTray.y-.08f)) return false;
            BlockOperation((dirty?"X03 外围区污染 ":"X06 掉落或未归位 ")+(atCart?PairId:ActiveTool.name),true);
            return true;
        }

        bool BlockOperation(string reason,bool lost=false,bool terminal=false)
        {
            holdContact=0;
            if(!intake.Record(StepId,reason,"异常")) return false;
            block=reason;
            needsRecheck|=reason.StartsWith("X01") || reason.StartsWith("X03");
            ended=terminal;
            if(lost)
            {
                toolLost=true;
                if(carrying) LoseSpecimen();
                if(atCart && !LockedBlade)
                {
                    Blade.ForceHandsRelease();
                    Blade.gameObject.SetActive(false);
                }
                ActiveTool.ForceHandsRelease();
                ActiveTool.gameObject.SetActive(false);
            }
            ShowExcision();
            return true;
        }

        void ResolveBlock()
        {
            if(ended)
            {
                if(!trainingStopped)
                {
                    if(!intake.Record(StepId,"求助指导医师，本轮停止，保留未完成状态","中止")) return;
                    trainingStopped=true;
                    intake.Nurse();
                }
                intake.rig.ReturnToHall();
                return;
            }
            if(!BothGloved || HandsHoldingAnything()) { intake.Notice("请先放下器械并确认手套。",true); return; }
            if(!SignInCompleted || !ReadyToConfirm || !TimeOutConfirmed)
            { intake.Notice("核查条件仍不满足。请恢复条件或暂停返回大厅。",true); return; }
            if(toolLost && (CurrentStage==Stage.S27 || CurrentStage==Stage.S28))
            {
                if(!intake.Record(StepId,"隔离原组 "+PairId+"，待护士补发，须重新装配、核对与交接","纠正")) return;
                void ReplacePair()
                {
                    if(!LockedBlade) Destroy(Blade.gameObject);
                    Destroy(Handle.gameObject);
                    Renew(0); Renew(1);
                    toolLost=false;
                    block=null;
                    outsideTime=0;
                    PreparePair();
                }
                if(atCart) { ReplacePair(); ShowExcision(); }
                else Travel(Stage.S27,ReplacePair,true);
                return;
            }
            if(!intake.Record(StepId,"指导复核 "+block+(toolLost?"，换发 "+ActiveTool.name+"R":"，保留已核实进度"),"纠正")) return;
            if(Case.residual && (CurrentStage==Stage.S35 || CurrentStage==Stage.S38))
            { Case.residual=false; Contacts=0; }
            if(toolLost)
            {
                if(ActiveTool==Forceps) Renew(2);
                else if(ActiveTool==gauze) Renew(6);
                else ActiveTool.name+="R";
                ActiveTool.gameObject.SetActive(true);
                Put(ActiveTool,FieldTray+Vector3.up*.04f,Quaternion.identity);
                toolLost=false;
            }
            if(specimenLost) RecoverSpecimen();
            intake.Nurse();
            outsideTime=0;
            block=null;
            pinchArmed=false;
            ShowExcision();
        }

        void Renew(int index)
        {
            var row=ledger[index];
            Isolate(row);
            row.item.name=row.id+="R";
            if(index==2) Forceps.name=row.id;
            if(index==6) gauze.name=row.id;
        }

        void ChooseExcision(int option)
        {
            if(intake.Busy || movingPrep) return;
            if(Stopped) { ResolveBlock(); return; }
            if(!ExcisionAllowed) { intake.Notice("请先复核前置条件。",true); return; }
            if(needsRecheck)
            {
                if(HandsHoldingAnything() || !intake.Record(StepId,"与护士重新确认患者、部位、术式、效果与无菌准备","读回")) return;
                needsRecheck=false;
                ShowExcision();
                return;
            }
            if(HandsHoldingAnything()) { intake.Notice("请先把器械放回台面。",true); return; }
            if(CurrentStage==Stage.S27) { ChooseAssembly(); return; }
            if(CurrentStage==Stage.S36) { ChooseSpecimen(option); return; }
            if(CurrentStage==Stage.S38 && cavityChecked)
            {
                if(option==1) intake.rig.ReturnToHall();
                else BeginRecount();
                return;
            }
            if(ActiveTool && (!AtBedToolHome || ActiveTool.body.velocity.sqrMagnitude>.01f))
            { intake.Notice("请把器械放回床旁台，等待放稳。",true); return; }
            if(CurrentStage==Stage.S29 || CurrentStage==Stage.S37 || CurrentStage==Stage.S38)
            { ChooseAssessment(); return; }
            if(Contacts<TargetCount || CurrentStage==Stage.S34 && !inDish)
            { intake.Notice("仍有未完成的操作，请查看提示。",true); return; }
            if(CurrentStage==Stage.S35 && (Case.residual || !InExchange(Specimen.position) || Bleeding || Obscured))
            { intake.Notice("请复核标本位置与创腔。",true); return; }
            if(!FinishStep(TissueResult())) return;
            if(CurrentStage==Stage.S28 || CurrentStage==Stage.S35)
            {
                ActiveTool.gameObject.SetActive(false);
                ActiveTool=null;
            }
            if(CurrentStage==Stage.S30) Expose();
            SetExcisionStep(CurrentStage+1);
        }

        void ShowExcision()
        {
            bool first=CurrentStage<=Stage.S32;
            int index=(int)CurrentStage-(int)(first?Stage.S27:Stage.S33);
            string title=StepId+"    "+(first?"装配与显露":"标本与创腔");
            intake.Layout(title,index,6,true);
            if(!BothGloved)
                intake.Content("已暂停","手套接触外围区。请把物品放下。\n将"+(!gloved[0]?"左手":"右手")+"伸入同侧蓝圈补换。","补换后须复核。","等待换套");
            else if(Stopped)
                intake.Content(ended?"停止本轮操作":"已暂停操作",block+"\n"+(toolLost?"原件已隔离，需要护士补发。":"请停止操作并求助。"),
                    ended?"超出训练范围，保留记录。":"放下器械后复核。",ended?"求助并返回大厅":toolLost?"护士补发":"求助复核");
            else if(needsRecheck)
                intake.Content("重新读回","身份    "+intake.patientName+"    部位    "+intake.plannedSite+"\n术式    "+intake.plannedProcedure+"\n局麻效果与无菌准备已复核。","请与护士重新确认。","确认五项");
            else if(CurrentStage==Stage.S27) ShowAssembly();
            else if(CurrentStage==Stage.S36) ShowSpecimen();
            else if(CurrentStage==Stage.S29 || CurrentStage==Stage.S37 || CurrentStage==Stage.S38) ShowAssessment();
            else ShowTissue();
            SyncBoard(title,intake.heading.text,intake.note.text);
        }
    }
}
