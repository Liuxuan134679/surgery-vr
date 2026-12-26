using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ShuQi.VR
{
    // S12 麻醉前核查（Sign In，首次团队核查，作为 PreopCheck 的分部实现）。
    // 1. 停手状态下逐项读回：身份与术式、部位与标记、知情同意、过敏与用药、体位照明与局麻应急准备（不照搬全麻插管项）；
    // 2. 任一漏项阻断推进；撤销任一前置条件或核查标记即自动撤回确认与准备区授权；
    // 3. 覆盖 X01 信息冲突团队复核、X13 患者异常不适立即暂停求助（不编造抢救用药）；
    // 4. 护士确认后开放 C_PreparationArea，单实例备物包防重复发放且暂停期间冻结递送。
    public sealed partial class PreopCheck
    {
        public enum SignInPage { Menu, Item, ConflictStop, DiscomfortStop, Aborted, Finished }
        public SignInPage CurrentSignIn { get; private set; }
        public bool SignInCompleted { get; private set; }
        public bool SignInAborted { get; private set; }
        public bool PreparationAreaUnlocked { get; private set; }
        public int IssuedPrepPackCount { get; private set; }

        public const string SignInStep="S12";
        public const string SignInPrepPackId="PREP-CASE01-01";
        public const string SignInPrepPackObjectName="PreparedSupplyPack_CASE01";
        const int SignInItemCount=5;

        static readonly string[] SignInShortTags={"身份术式","部位标记","知情同意","过敏用药","准备应急"};
        static readonly string[] SignInTitles={
            "患者身份与拟行术式",
            "手术部位与体表标记",
            "知情同意与患者意愿",
            "过敏、用药与既往反应",
            "体位照明与局麻应急准备"
        };

        [Header("S12 麻醉前核查 Sign In 与准备区开放（教学占位，待医学审核）")]
        public Transform preparationArea;
        public Transform preparationStand;
        public Transform preparationGuideBoard;
        public GameObject preparationReadyBeacon;
        public GameObject preparedSupplyPack;
        [Tooltip("清醒局麻基线观察与应急呼叫准备是否就绪（不机械照搬全麻气管插管项目）")]
        public bool baselineEmergencyReady=true;
        [Tooltip("勾选后模拟 S12 期间患者突然出现心慌头晕等明显异常不适（X13），验证立即暂停与呼叫指导")]
        public bool patientAbnormalDiscomfort;

        [NonSerialized] public bool[] signInConfirmed=new bool[SignInItemCount];
        [NonSerialized] public int signInTab;
        [NonSerialized] public int activeSignInItem;
        [NonSerialized] public bool signInDelivering;

        bool prepPackIssuedOnce;
        bool x13TeamCalled;
        int signInConflictItem=-1;
        string signInStopReason;
        Coroutine signInDeliveryRoutine;

        public void EnsureSignInRig(Material guideAsset=null,Material packAsset=null,Material stripeAsset=null)
        {
            var room=transform.parent;
            if(!room) return;
            if(!preparationArea) preparationArea=room.Find("C_PreparationArea");
            if(!preparationStand) preparationStand=room.Find("G_PlayerStandpoints/Spawn_Preparation");
            if(preparationArea && !preparationGuideBoard) preparationGuideBoard=preparationArea.Find("PreparationGuide_StaticUI");
            if(!preparationArea) return;

            var guide=guideAsset?guideAsset:RuntimeOrSharedMat("MarkerGuide",GuideAqua,true);
            var packMat=packAsset?packAsset:RuntimeOrSharedMat("Pale",new Color(.71f,.87f,.85f));
            var stripeMat=stripeAsset?stripeAsset:RuntimeOrSharedMat("White",new Color(.94f,.97f,.96f));
            int ignoreRay=LayerMask.NameToLayer("Ignore Raycast");

            if(!preparationReadyBeacon)
            {
                var ring=preparationArea.Find("PreparationReadyRing");
                if(!ring)
                {
                    var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    RemoveCollider(cube);
                    cube.name="PreparationReadyRing";
                    ring=cube.transform;
                    ring.SetParent(preparationArea,false);
                }
                Vector3 standPos=preparationStand?preparationStand.position:new Vector3(-2.73f,0f,-.05f);
                ring.position=new Vector3(standPos.x,.016f,standPos.z);
                ring.localScale=new Vector3(.68f,.006f,.62f);
                if(ignoreRay>=0) ring.gameObject.layer=ignoreRay;
                ring.GetComponent<Renderer>().sharedMaterial=guide;
                preparationReadyBeacon=ring.gameObject;
                preparationReadyBeacon.SetActive(false);
            }

            if(!preparedSupplyPack)
            {
                var existing=preparationArea.Find(SignInPrepPackObjectName);
                if(!existing)
                {
                    var root=new GameObject(SignInPrepPackObjectName).transform;
                    root.SetParent(preparationArea,false);
                    var surf=preparationArea.Find("SM_OPR_Table_02/IntakeTableSurface");
                    Vector3 basePos=surf?surf.position+new Vector3(.22f,.042f,-.14f):new Vector3(-2.42f,.89f,.58f);
                    root.position=basePos;
                    root.rotation=Quaternion.identity;

                    var body=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    RemoveCollider(body);
                    body.name="SealedPackBody";
                    body.transform.SetParent(root,false);
                    body.transform.localPosition=Vector3.zero;
                    body.transform.localScale=new Vector3(.22f,.048f,.16f);
                    body.GetComponent<Renderer>().sharedMaterial=packMat;

                    var tag=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    RemoveCollider(tag);
                    tag.name="PackIndicatorTag_"+SignInPrepPackId;
                    tag.transform.SetParent(root,false);
                    tag.transform.localPosition=new Vector3(0f,.026f,0f);
                    tag.transform.localScale=new Vector3(.17f,.004f,.042f);
                    tag.GetComponent<Renderer>().sharedMaterial=stripeMat;

                    var seal=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    RemoveCollider(seal);
                    seal.name="SterileStripe";
                    seal.transform.SetParent(root,false);
                    seal.transform.localPosition=new Vector3(0f,.027f,.045f);
                    seal.transform.localScale=new Vector3(.17f,.004f,.018f);
                    seal.GetComponent<Renderer>().sharedMaterial=guide;

                    existing=root;
                }
                if(ignoreRay>=0) foreach(var t in existing.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=ignoreRay;
                preparedSupplyPack=existing.gameObject;
                preparedSupplyPack.SetActive(false);
            }

            if(!Application.isPlaying || CurrentStage!=Stage.S12)
            {
                PreparationAreaUnlocked=false;
                SyncPreparationAreaVisuals();
            }
        }

        void SyncPreparationAreaVisuals()
        {
            if(preparationReadyBeacon) preparationReadyBeacon.SetActive(PreparationAreaUnlocked);
            if(preparedSupplyPack && !PreparationAreaUnlocked) preparedSupplyPack.SetActive(false);
            if(!preparationGuideBoard && preparationArea) preparationGuideBoard=preparationArea.Find("PreparationGuide_StaticUI");
            if(!preparationGuideBoard) return;
            var canvas=preparationGuideBoard.Find("Canvas");
            if(!canvas) return;
            void Set(string child,string val) { var t=canvas.Find(child)?.GetComponent<Text>(); if(t) t.text=val; }
            Set("Title",PreparationAreaUnlocked?"C 清洁准备区（S12 核查已开放）":"C 清洁准备区（待 S12 首次核查开放）");
            Set("Context",PreparationAreaUnlocked
                ?"已就位备物包 "+SignInPrepPackId+"  ·  备物位 Spawn_Preparation 已解锁"
                :"麻醉前首次团队核查（Sign In）全部通过前禁止进入无菌备物与局麻");
            Set("Footer",PreparationAreaUnlocked?"下一步 S13 检查器械与耗材包装":"漏项或前置条件失效将立即撤回开放");
        }

        public string GetSignInPrereqError(int index,out bool isX01)
        {
            isX01=false;
            switch(index)
            {
                case 0:
                    if(!intake.assessmentComplete || string.IsNullOrWhiteSpace(intake.patientName) ||
                       string.IsNullOrWhiteSpace(intake.birthDate) || intake.plannedSite!="上背部" || intake.plannedProcedure!="浅表脂肪瘤切除术")
                    { isX01=true; return "术前评估未完成或超出上背部浅表局麻病例范围"; }
                    if(intake.bandName!=intake.patientName)
                    { isX01=true; return "腕带姓名与病历不符（腕带 "+intake.bandName+" / 病历 "+intake.patientName+"）"; }
                    if(intake.bandBirthDate!=intake.birthDate)
                    { isX01=true; return "腕带出生日期与病历不符（腕带 "+intake.bandBirthDate+" / 病历 "+intake.birthDate+"）"; }
                    if(intake.statedProcedure!=intake.plannedProcedure)
                    { isX01=true; return "患者陈述术式与病历不符（陈述 "+intake.statedProcedure+" / 病历 "+intake.plannedProcedure+"）"; }
                    if(intake.statedSite!=intake.plannedSite)
                    { isX01=true; return "患者陈述部位与病历不符（陈述 "+intake.statedSite+" / 病历 "+intake.plannedSite+"）"; }
                    return null;

                case 1:
                    if(!lesionPalpated) return "尚未完成上背部病灶触诊核实";
                    if(!markCompleted || CoveredCount<5 || !inkTrail || !inkTrail.gameObject.activeInHierarchy || inkTrail.positionCount<5)
                    { isX01=true; return "上背部体表切口标记缺失或不完整（须保持 5/5 有效标记）"; }
                    return null;

                case 2:
                {
                    string conflict=ConsentConflict;
                    if(conflict!=null) { isX01=true; return conflict; }
                    if(patientRefuses || ConsentRefused) return "患者已撤回或拒绝继续当前手术";
                    if(!consentExplained || !consentRecordVerified || !consentWillingnessConfirmed)
                        return "知情同意说明、条款核对或患者意愿未完整确认";
                    return null;
                }

                case 3:
                {
                    SyncAll();
                    var pending=cards.Where(c=>!c.Resolved).Select(c=>c.label).ToArray();
                    if(pending.Length>0) return "存在未核实或待指导复核的问询项："+string.Join("、",pending);
                    return null;
                }

                case 4:
                    if(!postureAdjusted || !headSupportPlaced || !limbSupportPlaced || !privacyCoverPlaced || patientDiscomfort || !comfortConfirmed)
                        return "俯卧体位支撑、下身隐私遮盖或患者舒适度条件已失效";
                    if(!lightPowerOn) return "手术无影灯处于关闭状态，病灶视野照明不足";
                    if(LightBeamOccluded) return "手术无影灯光路被遮挡，病灶视野不清";
                    if(!LightAimedAtLesion) return "手术无影灯尚未对准上背部病灶";
                    if(!bedHeightAdjusted || !BedHeightErgonomic) return "手术床高度未处于已校准的顺手区间";
                    if(!leftReachConfirmed || !rightReachConfirmed || !zoneRuleConfirmed) return "两侧台面可达性或无菌分区规则尚未确认";
                    if(!baselineEmergencyReady) return "清醒局麻基线观察与应急呼叫准备未就绪";
                    return null;
            }
            return null;
        }

        public bool IsSignInItemValid(int index)
        {
            if(index<0 || index>=SignInItemCount) return false;
            return signInConfirmed!=null && signInConfirmed.Length==SignInItemCount
                && signInConfirmed[index] && GetSignInPrereqError(index,out _)==null;
        }

        public int ConfirmedValidCount
        {
            get
            {
                int c=0;
                for(int i=0;i<SignInItemCount;i++) if(IsSignInItemValid(i)) c++;
                return c;
            }
        }

        public bool AllSignInItemsValid => !patientAbnormalDiscomfort && ConfirmedValidCount==SignInItemCount;

        // 主动删除/撤销某项核查标记（用于运行时测试“删除一个核查标记即阻断局麻与准备区”）
        public void RevokeSignInItem(int index,string reason="核查标记被撤销")
        {
            if(signInConfirmed==null || index<0 || index>=signInConfirmed.Length) return;
            signInConfirmed[index]=false;
            if(InPreparation || InField) { SuspendPreparation(); return; }
            SyncSignInPrerequisites(true,SignInTitles[index]+"（"+reason+"）");
        }

        public bool BeginSignIn()
        {
            if(!WorkspaceCompleted || CurrentStage==Stage.S12) return false;
            EnsureSignInRig();
            if(signInDeliveryRoutine!=null) { StopCoroutine(signInDeliveryRoutine); signInDeliveryRoutine=null; }
            signInDelivering=false;
            SignInCompleted=false;
            SignInAborted=false;
            PreparationAreaUnlocked=false;
            x13TeamCalled=false;
            signInConflictItem=-1;
            signInStopReason=null;
            signInTab=0;
            activeSignInItem=0;
            signInConfirmed=new bool[SignInItemCount];
            SyncPreparationAreaVisuals();

            intake.EnsureActions(4);
            if(!intake.Record(SignInStep,"开始麻醉前首次团队核查（Sign In）","流程")) return false;
            CurrentStage=Stage.S12;
            if(patientAbnormalDiscomfort) ShowSignIn(SignInPage.DiscomfortStop);
            else ShowSignIn(SignInPage.Menu);
            return true;
        }

        void UpdateSignIn()
        {
            if(CurrentStage!=Stage.S12 || intake.Busy) return;
            SyncSignInPrerequisites(true,null);
        }

        void SyncSignInPrerequisites(bool allowUiRedirect,string explicitReason)
        {
            if(signInConfirmed==null || signInConfirmed.Length!=SignInItemCount)
                signInConfirmed=new bool[SignInItemCount];

            int firstRevoked=-1;
            string revokedReason=explicitReason;
            for(int i=0;i<SignInItemCount;i++)
            {
                string err=GetSignInPrereqError(i,out _);
                if(signInConfirmed[i] && err!=null)
                {
                    signInConfirmed[i]=false;
                    if(firstRevoked<0) firstRevoked=i;
                    if(string.IsNullOrEmpty(revokedReason)) revokedReason=SignInTitles[i]+"（"+err+"）";
                }
            }

            if(patientAbnormalDiscomfort && CurrentSignIn!=SignInPage.DiscomfortStop && CurrentSignIn!=SignInPage.Aborted)
            {
                CancelPendingSignInDelivery();
                if(SignInCompleted || PreparationAreaUnlocked)
                {
                    SignInCompleted=false;
                    PreparationAreaUnlocked=false;
                    SyncPreparationAreaVisuals();
                    intake.Record(SignInStep,"X13 患者出现异常不适，已撤回首次核查授权并暂停准备区开放","异常");
                }
                if(allowUiRedirect) ShowSignIn(SignInPage.DiscomfortStop);
                return;
            }

            bool missingAny=ConfirmedValidCount<SignInItemCount;
            if((SignInCompleted || PreparationAreaUnlocked || signInDelivering) && missingAny)
            {
                CancelPendingSignInDelivery();
                bool wasUnlocked=SignInCompleted || PreparationAreaUnlocked;
                SignInCompleted=false;
                PreparationAreaUnlocked=false;
                SyncPreparationAreaVisuals();
                if(firstRevoked<0) firstRevoked=Array.FindIndex(signInConfirmed,v=>!v);
                string msg=string.IsNullOrEmpty(revokedReason)
                    ?(firstRevoked>=0?SignInTitles[firstRevoked]+"核查确认已失效":"核查条件已变更")
                    :revokedReason;
                if(wasUnlocked)
                    intake.Record(SignInStep,"前置或核查条件失效，已撤回首次核查授权并关闭准备区："+msg,"异常");
                if(allowUiRedirect)
                {
                    if(firstRevoked>=0) signInTab=firstRevoked<3?0:1;
                    ShowSignIn(SignInPage.Menu);
                    intake.Notice("授权已撤回    "+msg+"。请恢复条件并重新向护士读回确认！",true);
                }
                return;
            }

            if(firstRevoked>=0 && allowUiRedirect && CurrentSignIn==SignInPage.Menu)
            {
                signInTab=firstRevoked<3?0:1;
                ShowSignIn(SignInPage.Menu);
                intake.Notice("确认已失效    "+revokedReason+"，请重新核实并读回。",true);
            }
        }

        void CancelPendingSignInDelivery()
        {
            if(signInDeliveryRoutine!=null) { StopCoroutine(signInDeliveryRoutine); signInDeliveryRoutine=null; }
            signInDelivering=false;
        }

        void ActivateSinglePrepPack()
        {
            EnsureSignInRig();
            if(preparedSupplyPack) preparedSupplyPack.SetActive(resumeStage==Stage.None || resumeStage==Stage.S13);
            if(!prepPackIssuedOnce)
            {
                prepPackIssuedOnce=true;
                IssuedPrepPackCount=1;
            }
            SyncPreparationAreaVisuals();
        }

        IEnumerator DeliverSignInRoutine()
        {
            float elapsed=0f;
            const float duration=.35f;
            while(elapsed<duration)
            {
                // 手术暂停时冻结护士递送计时，恢复后继续同一请求而不重复生成物品
                if(!HallRigUI.GameplayPaused && !intake.rig.ManualPause && !intake.rig.TrackingSuspended)
                    elapsed+=Time.deltaTime;
                yield return null;
            }
            signInDeliveryRoutine=null;
            signInDelivering=false;
            SyncSignInPrerequisites(false,null);
            if(!AllSignInItemsValid)
            {
                ShowSignIn(patientAbnormalDiscomfort?SignInPage.DiscomfortStop:SignInPage.Menu);
                intake.Notice("递送中止    核查前置条件在确认期间发生变化，请重新复核后再提交。",true);
                yield break;
            }
            string delivery=resumeStage==Stage.None?"已完成麻醉前首次团队核查（Sign In），护士已确认并开放 C 准备区（备物 "+PackId+"）"
                :"已完成首次核查复核，保留备物 "+PackId+" 与原有进度";
            if(!intake.Record(SignInStep,delivery,resumeStage==Stage.None?"完成":"纠正"))
            {
                ShowSignIn(SignInPage.Menu);
                yield break;
            }
            SignInCompleted=true;
            PreparationAreaUnlocked=true;
            ActivateSinglePrepPack();
            intake.Nurse();
            ShowSignIn(SignInPage.Finished);
        }

        void ChooseSignIn(int option)
        {
            SyncSignInPrerequisites(false,null);
            if(patientAbnormalDiscomfort && CurrentSignIn!=SignInPage.DiscomfortStop && CurrentSignIn!=SignInPage.Aborted)
            {
                ShowSignIn(SignInPage.DiscomfortStop);
                return;
            }

            switch(CurrentSignIn)
            {
                case SignInPage.Menu:
                    if(signInDelivering)
                    {
                        intake.Notice("护士正在确认核查结果并安放 C 区备物，同一请求不重复发放物品。");
                        return;
                    }
                    if(HandsHoldingAnything())
                    {
                        if(intake.Record(SignInStep,"未放下手中物品即尝试执行麻醉前团队核查","错误"))
                            intake.Notice("请先停手并放下手中物品，保持空手状态逐项读回团队核查！",true);
                        return;
                    }
                    if(signInTab==0)
                    {
                        if(option<3)
                        {
                            activeSignInItem=option;
                            ShowSignIn(SignInPage.Item);
                            return;
                        }
                        signInTab=1;
                        ShowSignIn(SignInPage.Menu);
                        return;
                    }
                    else
                    {
                        if(option==0 || option==1)
                        {
                            activeSignInItem=3+option;
                            ShowSignIn(SignInPage.Item);
                            return;
                        }
                        if(option==2)
                        {
                            signInTab=0;
                            ShowSignIn(SignInPage.Menu);
                            return;
                        }

                        var missing=new List<string>();
                        for(int i=0;i<SignInItemCount;i++)
                            if(!IsSignInItemValid(i)) missing.Add(SignInTitles[i]);
                        if(missing.Count>0)
                        {
                            if(intake.Record(SignInStep,"漏项或失效：尚未确认 "+string.Join("、",missing),"提示"))
                                intake.Notice("漏项阻断    尚未读回确认："+string.Join("、",missing)+"。全部核实前不开放准备区！",true);
                            return;
                        }
                        if(!intake.Record(SignInStep,"首次团队核查五项读回齐全，请求护士确认并开放 C 准备区")) return;
                        signInDelivering=true;
                        intake.Nurse();
                        ShowSignIn(SignInPage.Menu);
                        intake.Notice("护士    「收到首次团队核查读回，正在登记并开放 C 清洁准备区……」");
                        signInDeliveryRoutine=StartCoroutine(DeliverSignInRoutine());
                    }
                    break;

                case SignInPage.Item:
                {
                    if(HandsHoldingAnything())
                    {
                        if(intake.Record(SignInStep,"持物状态下尝试读回确认 "+SignInTitles[activeSignInItem],"错误"))
                            intake.Notice("停手要求    请先放下手中物品，再向护士读回核查内容。",true);
                        return;
                    }
                    string err=GetSignInPrereqError(activeSignInItem,out bool isX01);
                    if(err!=null)
                    {
                        if(option==2) { ShowSignIn(SignInPage.Menu); return; }
                        if(option==1)
                        {
                            if(intake.Record(SignInStep,"前置条件不满足时试图强行确认 "+SignInTitles[activeSignInItem]+" · "+err,"错误"))
                                intake.Notice("阻断通过    "+err+"！必须先复核纠正后再读回。",true);
                            return;
                        }
                        if(isX01)
                        {
                            signInConflictItem=activeSignInItem;
                            signInStopReason=err;
                            signInConfirmed[activeSignInItem]=false;
                            if(intake.Record(SignInStep,"X01 "+SignInTitles[activeSignInItem]+"异常 · "+err,"异常"))
                                ShowSignIn(SignInPage.ConflictStop);
                            return;
                        }
                        // 非 X01 前置条件恢复（如 S07 风险复核、S10 减压、S11 重新开灯或移除遮挡、应急准备复位）
                        if(!RestoreNonX01Prerequisite(activeSignInItem)) return;
                        ShowSignIn(SignInPage.Item);
                        intake.Notice("护士    「已配合恢复"+SignInShortTags[activeSignInItem]+"前置条件，请核对后向我读回确认。」");
                        return;
                    }

                    if(option==2) { ShowSignIn(SignInPage.Menu); return; }
                    if(option==1)
                    {
                        if(intake.Record(SignInStep,"请求护士协查 "+SignInTitles[activeSignInItem],"求助"))
                        {
                            intake.Nurse();
                            intake.Notice("护士    「已协查"+SignInShortTags[activeSignInItem]+"基线记录无误，请由术者向团队正式读回确认。」");
                        }
                        return;
                    }
                    bool already=signInConfirmed[activeSignInItem];
                    if(!intake.Record(SignInStep,(already?"重新读回确认：":"已读回确认：")+SignInTitles[activeSignInItem])) return;
                    signInConfirmed[activeSignInItem]=true;
                    intake.Nurse();
                    string reply=NurseReplyForItem(activeSignInItem);
                    if(activeSignInItem<3 && IsSignInItemValid(0) && IsSignInItemValid(1) && IsSignInItemValid(2)
                       && (!IsSignInItemValid(3) || !IsSignInItemValid(4)))
                        signInTab=1;
                    ShowSignIn(SignInPage.Menu);
                    intake.Notice(reply);
                    break;
                }

                case SignInPage.ConflictStop:
                    if(!intake.Record(SignInStep,"X01 团队已复核并纠正 "+SignInTitles[Mathf.Clamp(signInConflictItem,0,4)]+" 冲突，返回重新读回","纠正")) return;
                    ApplyX01TeamCorrection(signInConflictItem);
                    if(signInConflictItem>=0 && signInConflictItem<SignInItemCount)
                        signInConfirmed[signInConflictItem]=false;
                    signInStopReason=null;
                    intake.Nurse();
                    ShowSignIn(SignInPage.Item);
                    intake.Notice("护士    「团队已完成复核补正，请术者重新核对并向我读回该项。」");
                    break;

                case SignInPage.DiscomfortStop:
                    if(!x13TeamCalled)
                    {
                        if(option==0)
                        {
                            if(!intake.Record(SignInStep,"X13 患者出现心慌头晕明显不适，已立即停止核查并呼叫指导医师团队","求助")) return;
                            x13TeamCalled=true;
                            intake.Nurse();
                            ShowSignIn(SignInPage.DiscomfortStop);
                        }
                        else
                        {
                            if(intake.Record(SignInStep,"X13 患者出现明显异常不适时未停止核查继续推进","错误"))
                                intake.Notice("X13 安全拦截    患者出现明显异常不适时严禁继续推进，必须立即呼叫指导医师团队！",true);
                        }
                    }
                    else
                    {
                        if(option==0)
                        {
                            if(!intake.Record(SignInStep,"X13 经指导医师评估患者症状平稳缓解，恢复并重新复核准备状态","纠正")) return;
                            patientAbnormalDiscomfort=false;
                            x13TeamCalled=false;
                            signInConfirmed[4]=false;
                            signInTab=1;
                            intake.Nurse();
                            ShowSignIn(SignInPage.Menu);
                            intake.Notice("指导医师    「评估平稳，请重新向护士读回确认『体位照明与局麻应急准备』后再继续。」");
                        }
                        else
                        {
                            if(!intake.Record(SignInStep,"X13 经指导医师评估决定暂停本轮手术，按规范安全中止","中止")) return;
                            SignInAborted=true;
                            SignInCompleted=false;
                            PreparationAreaUnlocked=false;
                            SyncPreparationAreaVisuals();
                            intake.Nurse();
                            ShowSignIn(SignInPage.Aborted);
                        }
                    }
                    break;

                case SignInPage.Aborted:
                    intake.rig.ReturnToHall();
                    break;
                case SignInPage.Finished:
                    if(option==0) BeginPreparation();
                    else intake.rig.ReturnToHall();
                    break;
            }
        }

        bool RestoreNonX01Prerequisite(int item)
        {
            if(item==3)
            {
                if(!intake.Record(SignInStep,"请求指导医师复核未处理的病史/过敏/用药风险项","纠正")) return false;
                foreach(var c in cards)
                {
                    c.asked=c.answered=true;
                    if(c.abnormal) c.reviewed=true;
                    c.needsReview=false;
                    c.recorded=true;
                }
                Completed=true;
                intake.Nurse();
                return true;
            }
            if(item==4)
            {
                if(!intake.Record(SignInStep,"配合护士恢复体位舒适度、无影灯照明与清醒局麻应急准备","纠正")) return false;
                patientDiscomfort=false;
                comfortConfirmed=true;
                lightPowerOn=true;
                simulateLightBlocked=false;
                if(!LightAimedAtLesion && lightHeadPivot && lipomaAnchor)
                {
                    Vector3 dir=(lipomaAnchor.position-lightHeadPivot.position).normalized;
                    lightHeadPivot.rotation=Quaternion.FromToRotation(Vector3.down,dir);
                    SnapLightHandleToSocket();
                }
                if(!BedHeightErgonomic)
                {
                    float fix=-bedHeightOffset;
                    if(surgicalBed) surgicalBed.position+=Vector3.up*fix;
                    if(bedFootprint) bedFootprint.position=new Vector3(bedFootprint.position.x,.06f,bedFootprint.position.z);
                    if(patientReferenceRoot) patientReferenceRoot.position+=Vector3.up*fix;
                    bedHeightOffset=0f;
                    Physics.SyncTransforms();
                }
                bedHeightAdjusted=true;
                leftReachConfirmed=rightReachConfirmed=zoneRuleConfirmed=true;
                baselineEmergencyReady=true;
                UpdateLightBeamVisuals();
                intake.Nurse();
                return true;
            }
            if(item==2 && !patientRefuses)
            {
                if(!intake.Record(SignInStep,"补齐知情同意说明与患者当前意愿复核","纠正")) return false;
                consentExplained=consentContentChecked=consentRecordVerified=consentWillingnessConfirmed=true;
                ConsentCompleted=true;
                intake.Nurse();
                return true;
            }
            return false;
        }

        void ApplyX01TeamCorrection(int item)
        {
            if(item==0)
            {
                intake.assessmentComplete=true;
                intake.bandName=intake.patientName;
                intake.bandBirthDate=intake.birthDate;
                intake.statedProcedure=intake.plannedProcedure;
                intake.statedSite=intake.plannedSite;
            }
            else if(item==1)
            {
                EnsureSiteRig();
                lesionPalpated=true;
                for(int i=0;i<checkpointHit.Length;i++) checkpointHit[i]=true;
                if(inkTrail)
                {
                    inkTrail.gameObject.SetActive(true);
                    if(inkTrail.positionCount<5)
                    {
                        inkTrail.positionCount=5;
                        for(int i=0;i<5;i++)
                        {
                            float z=Mathf.Lerp(-.022f,.022f,i/4f);
                            inkTrail.SetPosition(i,new Vector3(0f,SurfaceHeight(0f,z)+.002f,z));
                        }
                    }
                }
                markCompleted=true;
                SiteMarkCompleted=true;
            }
            else if(item==2)
            {
                consentPatientName=intake.patientName;
                consentProcedure=intake.plannedProcedure;
                consentSite=intake.plannedSite;
                consentRiskListed=true;
                consentSigned=true;
                consentExplained=consentContentChecked=consentRecordVerified=consentWillingnessConfirmed=true;
                ConsentCompleted=true;
            }
        }

        string NurseReplyForItem(int item)
        {
            switch(item)
            {
                case 0: return "护士    「身份双项、上背部浅表脂肪瘤切除计划与腕带复核一致，已登记。」";
                case 1: return "护士    「上背部病灶位置与体表切口标记清晰贴合，与病历部位一致。」";
                case 2: return "护士    「知情同意条款、签字与患者当前自愿手术意愿均已确认。」";
                case 3: return "护士    「过敏史、当前用药与既往局麻反应核对完毕，风险预案已同步。」";
                default: return "护士    「俯卧支撑、无影灯视野及清醒局麻应急准备就绪（不照搬全麻插管项）。」";
            }
        }

        string SignInChecklistSummary()
        {
            string Cell(int i,string ok,string errTxt)
            {
                string err=GetSignInPrereqError(i,out _);
                string st=IsSignInItemValid(i)?ok:err!=null?errTxt:"待读回核对";
                return (i+1)+"."+SignInShortTags[i]+" "+st;
            }
            string c0=Cell(0,"已确认(双项一致)","待重核(有冲突!)");
            string c1=Cell(1,"已确认(上背5/5)","待重核(标记异常)");
            string c2=Cell(2,"已确认(签字意愿)","待重核(记录异常)");
            string c3=Cell(3,cards!=null && cards.Any(c=>c.abnormal && c.reviewed)?"已确认(复核登记)":"已确认(三项核实)","待重核(有风险项)");
            string e4=GetSignInPrereqError(4,out _);
            string c4="5."+SignInShortTags[4]+" "+(IsSignInItemValid(4)
                ?"已确认（体位照明达标·清醒局麻应急就绪·非全麻）"
                :e4!=null?"待重核（照明/台高/体位或局麻应急条件未就绪）"
                :"待读回（体位照明与清醒局麻应急准备·非全麻项）");
            string c5="核查进度   已读回确认 "+ConfirmedValidCount+" / 5 项  ·  C 准备区："+(PreparationAreaUnlocked?"已开放":"待五项通过后开放");
            return c0+"      "+c1+"\n"+c2+"      "+c3+"\n"+c4+"\n"+c5;
        }

        string SignInItemDetailBody(int item,string err)
        {
            string header;
            switch(item)
            {
                case 0:
                    header="病历基线    "+intake.patientName+" / "+intake.birthDate+" / "+intake.plannedSite+" / "+intake.plannedProcedure+
                        "\n核对来源    "+intake.bandName+" / "+intake.bandBirthDate+" / "+intake.statedSite+" / "+intake.statedProcedure+
                        "\n读回摘要    确认双项身份、上背部与清醒局麻切除计划一致";
                    break;
                case 1:
                    header="目标病灶    上背部单发浅表脂肪瘤（触诊："+(lesionPalpated?"已核实":"未完成")+"）"+
                        "\n体表标记    患者参考系切口绘线 "+CoveredCount+"/5 点（"+(markCompleted && inkTrail && inkTrail.positionCount>=5?"贴合有效":"缺失")+"）"+
                        "\n读回摘要    确认上背部手术部位与体表切口标记清晰一致";
                    break;
                case 2:
                    header="同意记录    "+consentPatientName+" / "+consentSite+" / 签字："+(consentSigned?"已签":"未签")+" / 风险："+(consentRiskListed?"齐全":"缺失")+
                        "\n患者意愿    "+(patientRefuses || ConsentRefused?"表达顾虑并拒绝继续":consentWillingnessConfirmed?"理解清醒局麻过程并自愿继续":"待确认")+
                        "\n读回摘要    确认知情同意记录有效且患者当前自愿继续";
                    break;
                case 3:
                {
                    SyncAll();
                    string s=string.Join(" / ",cards.Select(c=>c.shortLabel+"："+(!c.Resolved?"待处理":c.abnormal?"异常已复核":"无异常")));
                    header="问询汇总    "+s+
                        "\n安全边界    疑点均交指导医师复核，初学者不自行医嘱停药"+
                        "\n读回摘要    确认过敏史、当前用药与既往局麻反应均已登记";
                    break;
                }
                default:
                    header="体位照明    俯卧支撑遮盖："+(headSupportPlaced && limbSupportPlaced && privacyCoverPlaced?"已就位":"缺项")+"  ·  无影灯："+(LightingValid?"直射无遮挡":"待恢复")+
                        "\n适用范围    清醒局麻小手术核查（应急："+(baselineEmergencyReady?"已就绪":"未就绪")+"，不机械照搬全麻项）"+
                        "\n读回摘要    确认体位舒适、视野可达且局麻应急准备就绪";
                    break;
            }
            if(err!=null) header+="\n当前阻断    "+err;
            return header;
        }

        void ShowSignIn(SignInPage page)
        {
            CurrentSignIn=page;
            int validCount=ConfirmedValidCount;
            int progressIdx=page==SignInPage.Finished?5:Mathf.Min(validCount,4);
            intake.Layout("S12  麻醉前核查 Sign In",progressIdx,6,true);

            string Mark(int i)=>IsSignInItemValid(i)?"✓":GetSignInPrereqError(i,out _)!=null?"!":"…";
            SyncBoard("S12 麻醉前核查（Sign In · 首次团队核查）",
                "身份"+Mark(0)+"  ·  部位"+Mark(1)+"  ·  同意"+Mark(2)+"  ·  过敏"+Mark(3)+"  ·  准备"+Mark(4),
                page==SignInPage.Finished && PreparationAreaUnlocked?"首次团队核查已通过  ·  C 清洁准备区已开放":
                page==SignInPage.Aborted?"X13 已按指导意见安全中止本轮":"漏项或前置条件失效均阻断准备区与局麻");

            switch(page)
            {
                case SignInPage.Menu:
                {
                    string title=signInDelivering?"护士正在登记核查并开放准备区":
                        validCount==SignInItemCount?"五项读回已齐全，请完成首次核查":
                        "麻醉前首次团队核查（第 "+(signInTab==0?"1–3":"4–5")+" 项 / 共 5 项）";
                    string hint=(Guided?"空手停手逐项向护士读回；漏项或前置失效禁止开放准备区。":"请逐项完成麻醉前团队读回核查。")+Unreviewed;

                    if(signInTab==0)
                    {
                        intake.Content(title,SignInChecklistSummary(),hint,
                            (IsSignInItemValid(0)?"已核：":"读回：")+SignInShortTags[0],
                            (IsSignInItemValid(1)?"已核：":"读回：")+SignInShortTags[1],
                            (IsSignInItemValid(2)?"已核：":"读回：")+SignInShortTags[2],
                            "后两项与提交");
                        int focus=!IsSignInItemValid(0)?0:!IsSignInItemValid(1)?1:!IsSignInItemValid(2)?2:3;
                        intake.Highlight(focus);
                    }
                    else
                    {
                        intake.Content(title,SignInChecklistSummary(),hint,
                            (IsSignInItemValid(3)?"已核：":"读回：")+SignInShortTags[3],
                            (IsSignInItemValid(4)?"已核：":"读回：")+SignInShortTags[4],
                            "返回前三项",
                            signInDelivering?"护士确认中...":"完成首次核查");
                        int focus=!IsSignInItemValid(3)?0:!IsSignInItemValid(4)?1:
                            (!IsSignInItemValid(0) || !IsSignInItemValid(1) || !IsSignInItemValid(2))?2:3;
                        intake.Highlight(focus);
                    }
                    break;
                }

                case SignInPage.Item:
                {
                    string err=GetSignInPrereqError(activeSignInItem,out bool isX01);
                    string title="团队读回    /    "+(activeSignInItem+1)+". "+SignInTitles[activeSignInItem];
                    string body=SignInItemDetailBody(activeSignInItem,err);
                    if(err!=null)
                    {
                        intake.Content(title,body,
                            (isX01?"X01 检测到核查信息或体表标记异常，请立即暂停并交虚拟团队复核！":"前置条件已变更或未满足，请先恢复条件后再读回确认。")+Unreviewed,
                            isX01?"暂停并团队复核":"协助恢复准备条件",
                            isX01?"强行读回通过":"跳过异常强行确认",
                            "返回核查清单");
                        intake.Notice((isX01?"X01 阻断    ":"前置未满足    ")+err,true);
                    }
                    else
                    {
                        intake.Content(title,body,
                            (Guided?"核对基线无误后向护士正式读回；护士确认后该项生效。":"请核对并向护士读回确认。")+Unreviewed,
                            IsSignInItemValid(activeSignInItem)?"重新读回确认":"向护士读回确认",
                            "请求护士协查",
                            "返回核查清单");
                    }
                    break;
                }

                case SignInPage.ConflictStop:
                    intake.Content("暂停核查    /    X01 核查信息或标记异常",
                        "发现问题    "+signInStopReason+"\n病历基线    "+intake.patientName+"  /  "+intake.birthDate+"  /  "+intake.plannedSite+"  /  "+intake.plannedProcedure+
                        "\n已暂停开放准备区与局麻流程，请交由虚拟团队复核补正。",
                        "X01    不得自行篡改病历或带冲突进入无菌准备与局麻。",
                        "请求团队复核纠正");
                    intake.Notice("X01    不得自行篡改病历或带冲突进入无菌准备与局麻。",true);
                    break;

                case SignInPage.DiscomfortStop:
                    if(!x13TeamCalled)
                    {
                        intake.Content("患者出现异常不适    /    X13 暂停常规主线",
                            "患者反馈    「我突然觉得心慌、有点头晕冒汗……」\n安全规范    立即停止当前核查与准备动作，呼叫指导医师/团队评估（首版仅训练识别与求助，不编造抢救用药）",
                            "X13    发现患者明显不适时严禁强行继续，请立即呼叫指导医师团队！"+Unreviewed,
                            "呼叫指导医师团队","忽略不适继续核查");
                        intake.Notice("X13    发现患者明显不适时严禁强行继续，请立即呼叫指导医师团队！",true);
                    }
                    else
                    {
                        intake.Content("指导医师到场评估    /    X13 情景处置",
                            "指导医师    「已评估患者生命体征与紧张相关反应（模拟教学情景，不涉及自行给药）。目前症状已缓解，可重核准备状态后继续，或按教学分支安全中止复盘。」",
                            "恢复主线后须重新向护士读回确认『体位照明与局麻应急准备』。"+Unreviewed,
                            "评估平稳，重核准备","按指导中止并复盘");
                    }
                    break;

                case SignInPage.Aborted:
                    intake.Content("已按指导意见安全中止本轮训练",
                        "中止原因    X13 麻醉前核查期间患者出现异常不适，经团队评估暂停本轮操作\n准备区状态  C 清洁准备区保持关闭，未开放局麻或手术器械",
                        "本轮核查与求助记录已完整保存，请返回学习大厅查看复盘。",
                        "返回大厅复盘");
                    intake.Notice("本轮核查与求助记录已完整保存，请返回学习大厅查看复盘。",true);
                    break;

                case SignInPage.Finished:
                    if(resumeStage!=Stage.None)
                    {
                        intake.Content("首次核查已恢复",
                            "护士    「五项核查已重新确认。」\n保留原有备物与清点进度。\n接续    "+(resumeStage==Stage.Gloves?"S15–S16":resumeStage.ToString()),
                            "请放下物品并站稳。","继续准备","返回大厅复盘");
                        break;
                    }
                    intake.Content("麻醉前首次团队核查（Sign In）完成",
                        "护士    「五项核查已确认，备物包已送达。」\n备物包    "+SignInPrepPackId+"\n下一步    前往 C 区检查包装并换手套",
                        "请先放下手中物品，站稳后再换位。",
                        "前往备物台","返回大厅复盘");
                    break;
            }
        }
    }
}
