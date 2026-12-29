using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        public Grabbable Syringe { get; private set; }
        public Vector3 NeedleTip=>Syringe.transform.TransformPoint(0,-.076f,0);
        public Vector3 TeachingSpot=>spot.position;
        public Vector3 ReturnSlot=>sharpsSlot.position;
        public float PushProgress { get; private set; }
        public bool SyringeDisposed { get; private set; }
        public bool TouchTested { get; private set; }
        public bool EffectConfirmed { get; private set; }
        public bool PatientPaused=>stopReason!=null;
        public bool TrainingStopped=>trainingStopped;
        public bool LabelVerified { get; private set; }
        string[] Labels=>new[]{Scenario.agent,Scenario.strength,Scenario.amount};
        static readonly string[] LabelNames={"名称","浓度","剂量"};
        static readonly Quaternion SyringeRest=Quaternion.Euler(0,0,90);
        Transform plunger,sharpsSlot,handoffTray;
        Vector3 sharpsHome;
        bool trayWasActive;
        GameObject slotHint;
        int labelRead,shownProgress;
        string verifiedAgent,verifiedStrength,verifiedAmount,stopReason;
        bool teamCalled,trainingStopped,pushArmed,releasePending,slotRelease,syringeLost,askedPatient;
        Hand pushHand;
        Vector3 ReleaseHome=>FieldTray+Vector3.up*.034f;
        string LabelCode=>Scenario.agent+"  /  "+Scenario.strength+"  /  "+Scenario.amount;
        bool LabelCurrent=>LabelVerified && !Scenario.wrongLabel && verifiedAgent==Scenario.agent &&
            verifiedStrength==Scenario.strength && verifiedAmount==Scenario.amount;

        void RememberLabel()
        {
            verifiedAgent=Scenario.agent;
            verifiedStrength=Scenario.strength;
            verifiedAmount=Scenario.amount;
            LabelVerified=true;
        }
        bool CanPush=>LabelCurrent && DrapePlaced && ExpandedDrape && ExpandedDrape.gameObject.activeInHierarchy
            && S19Ready && SignInCompleted && Syringe.name==ledger[8].id
            && !Scenario.pooling && !PatientPaused && !trainingStopped && !syringeLost && !SyringeDisposed;

        void ReadLabel(int option)
        {
            if(!DrapePlaced || Scenario.pooling || !S19Ready)
            { intake.Notice("准备条件已变更，暂停接收。",true); return; }
            if(option==1)
            {
                if(!Scenario.wrongLabel) { intake.Notice("护士    「请逐项比对并读回标签。」"); return; }
                if(!intake.Record("S22","护士收回错误标签，换回病例设定的模拟用品，重新读回","纠正")) return;
                Scenario.wrongLabel=false;
                labelRead=0;
                intake.Nurse();
                ShowField();
                return;
            }
            if(Scenario.wrongLabel || !Scenario.Valid)
            {
                labelRead=0;
                ShowField();
                if(intake.Record("S22","X01 模拟标签不一致，禁止接收","异常")) intake.Notice("标签与病例方案不符，请护士复核后更换。",true);
                return;
            }
            if(labelRead<3)
            {
                if(!intake.Record("S22","向护士读回"+LabelNames[labelRead]+"  "+Labels[labelRead],"读回")) return;
                labelRead++;
                intake.Nurse();
                ShowField();
                return;
            }
            if(!FinishStep("标签与模拟注射器状态核对通过 "+LabelCode+"  编号 "+ledger[8].id)) return;
            RememberLabel();
            CurrentStage=Stage.S23;
            ledger[8].item.gameObject.SetActive(false);
            if(!Syringe)
            {
                var go=Instantiate(ledger[8].source.gameObject,fieldStand);
                go.transform.SetPositionAndRotation(ReleaseHome,SyringeRest);
                plunger=go.transform.Find("Plunger");
                Syringe=PreparationBench.Grab(go,new Vector3(.026f,.085f,.026f));
                Syringe.OnReleaseEvent+=OnSyringeRelease;
            }
            Syringe.name=ledger[8].id;
            Syringe.gameObject.SetActive(true);
            ParkSyringe(false);
            spot.gameObject.SetActive(true);
            ShowField();
        }

        void ParkSyringe(bool locked)
        {
            pushArmed=releasePending=slotRelease=false;
            pushHand=null;
            Put(Syringe,ReleaseHome,SyringeRest,locked);
        }

        void EnableSharpsSlot()
        {
            sharpsSlot=handoffTableRoot.Find("SharpsSlot");
            // 将原 E 区盒子移至交接台近侧，避免玩家持物换站。
            sharpsHome=sharpsSlot.position;
            handoffTray=handoffTableRoot.Find("SM_OPR_Tray_01");
            trayWasActive=handoffTray && handoffTray.gameObject.activeSelf;
            if(trayWasActive) handoffTray.gameObject.SetActive(false);
            var surface=handoffTableRoot.Find("SM_OPR_Table_03/HandoffTableSurface").GetComponent<BoxCollider>().bounds;
            // 盒盖宽 25 cm，留在交接台靠术者的角上。
            var nearest=new Vector3(surface.max.x-.135f,sharpsSlot.position.y,surface.max.z-.125f);
            MoveSharpsBox(nearest);
            slotHint=Prop(handoffTableRoot,"SharpsGate",ReturnSlot+Vector3.up*.006f,new Vector3(.15f,.005f,.084f),Gold).gameObject;
            prepBench.Label(slotHint.transform,"锐器入口",.132f,new Vector3(0,.006f,0),90);
        }

        void MoveSharpsBox(Vector3 destination)
        {
            var shift=destination-sharpsSlot.position;
            foreach(var part in new[]{"SharpsContainer_PrimitivePlaceholder","SharpsLid","SharpsSlot"})
                handoffTableRoot.Find(part).position+=shift;
        }

        bool AtSlot()
        {
            var d=sharpsSlot.InverseTransformDirection(NeedleTip-ReturnSlot);
            return Mathf.Abs(d.x)<.077f && Mathf.Abs(d.z)<.045f && d.y>=-.018f && d.y<.085f
                && Vector3.Dot(Syringe.transform.up,sharpsSlot.up)>.32f;
        }

        void OnSyringeRelease(Hand hand,Grabbable item)
        {
            if(SyringeDisposed || item!=Syringe || PatientPaused || trainingStopped) return;
            if(CurrentStage==Stage.S23)
            {
                releasePending=!OnTray(item);
                return;
            }
            if(CurrentStage!=Stage.S24) return;
            releasePending=true;
            slotRelease=!intake.Busy && !suspendedPrep && AtSlot() && item.name==ledger[8].id;
        }

        void UpdateSyringe()
        {
            if(syringeLost || SyringeDisposed || !Syringe) return;
            var hand=Holding(Syringe);
            if(CurrentStage==Stage.S24)
            {
                if(hand || Syringe.beingGrabbed)
                {
                    releasePending=false;
                    Tint(slotHint.GetComponent<Renderer>(),AtSlot()?Mint:Gold);
                    return;
                }
                if(!releasePending) return;
                if(slotRelease)
                {
                    Put(Syringe,ReturnSlot+Vector3.up*.09f,Quaternion.identity,true);
                    if(!FinishStep("锐器入口已核对并回收 "+Syringe.name)) return;
                    CompleteDisposal();
                    return;
                }
                MarkSyringeLost("误投或未对准锐器入口");
                return;
            }

            if(!hand)
            {
                if(!Syringe.beingGrabbed && !Syringe.IsHeld() && !OnTray(Syringe) && (releasePending || Syringe.transform.position.y<FieldTray.y+.09f))
                    MarkSyringeLost("模拟针具掉落");
                return;
            }
            releasePending=false;
            if(!CanPush)
            {
                pushArmed=false;
                intake.Notice("模拟方案或准备状态已变更，停用推杆，请放回右侧托盘并复核。",true);
                return;
            }
            if(hand!=pushHand) { pushHand=hand; pushArmed=false; }
            float axis=hand.GetSqueezeAxis();
            if(axis<.2f) pushArmed=true;
            var d=operationSiteRoot.InverseTransformPoint(NeedleTip);
            bool contact=Vector3.Distance(NeedleTip,TeachingSpot)<.033f && d.y>=.009f;
            Tint(spot.GetComponent<Renderer>(),contact?Mint:Gold);
            if(!contact || !pushArmed || axis<.22f)
            {
                if(axis>.3f && !contact) intake.Notice("未接触示教目标，推杆已暂停。",true);
                return;
            }
            PushProgress=Mathf.Min(1,PushProgress+axis*Time.deltaTime*.65f);
            plunger.localPosition=Vector3.up*Mathf.Lerp(.065f,.026f,PushProgress);
            if(Scenario.injectionPain && PushProgress>=.22f) { StopForPatient(false); return; }
            int pct=Mathf.FloorToInt(PushProgress*100);
            if(shownProgress!=pct)
            {
                shownProgress=pct;
                intake.Notice("患者    「能感觉到接触。」     模拟推杆    "+pct+" %");
            }
            if(PushProgress<1) return;
            if(!FinishStep("示教目标有效接触，模拟推杆已完成 "+Syringe.name)) return;
            PulseHaptic(hand.left);
            CurrentStage=Stage.S24;
            spot.gameObject.SetActive(false);
            EnableSharpsSlot();
            ShowField();
        }

        void MarkSyringeLost(string why)
        {
            if(!intake.Record(StepId,"X06 "+why+"，隔离 "+Syringe.name,"异常")) return;
            syringeLost=true;
            Syringe.isGrabbable=false;
            ShowField();
        }

        void CompleteDisposal()
        {
            SyringeDisposed=true;
            releasePending=syringeLost=false;
            Syringe.isGrabbable=false;
            Syringe.gameObject.SetActive(false);
            slotHint.SetActive(false);
            MoveSharpsBox(sharpsHome);
            if(trayWasActive) handoffTray.gameObject.SetActive(true);
            Tint(ledger[8].tile,Navy);
            StartWait(Stage.S25);
        }

        void ChooseAnaesthesia(int option)
        {
            if(CurrentStage==Stage.S22) { ReadLabel(option); return; }
            if(syringeLost)
            {
                if(CurrentStage==Stage.S24)
                {
                    if(!FinishStep("X06 护士协助回收并核对 "+Syringe.name+"，非正常投放")) return;
                    CompleteDisposal();
                }
                else
                {
                    string next=Syringe.name+"R";
                    if(!intake.Record("S23","X06 护士隔离回收 "+Syringe.name+"，更换 "+next+"，保留已记录进度并重新核对","纠正")) return;
                    Isolate(ledger[8]);
                    ledger[8].id=ledger[8].item.name=next;
                    Syringe.gameObject.SetActive(false);
                    syringeLost=LabelVerified=false;
                    labelRead=0;
                    spot.gameObject.SetActive(false);
                    CurrentStage=Stage.S22;
                    intake.Nurse();
                    ShowField();
                }
                return;
            }
            if(CurrentStage==Stage.S23)
            {
                if(!OnTray(Syringe)) { intake.Notice("请把示教注射器放回右侧台面。",true); return; }
                if(!intake.Record("S23","请求护士复核模拟标签与准备条件","求助")) return;
                LabelVerified=false;
                labelRead=0;
                Syringe.gameObject.SetActive(false);
                spot.gameObject.SetActive(false);
                CurrentStage=Stage.S22;
                ShowField();
                return;
            }
            if(CurrentStage==Stage.S24) { intake.Notice("需将持有的本轮针具对准右侧金色入口后松开握持键。"); return; }
            if(DemoRemaining>0 || !TouchTested)
            { intake.Notice("请完成观察并空手触碰示教点，再询问患者。",true); return; }
            if(Scenario.testPain || Scenario.patientDistress)
            { StopForPatient(Scenario.patientDistress); return; }
            if(!askedPatient)
            {
                if(!intake.Record("S25","询问患者，反馈有触感、无痛","问答")) return;
                askedPatient=true;
                ShowField();
                return;
            }
            if(!SyringeDisposed || !LabelCurrent || !DrapePlaced || Scenario.pooling)
            { intake.Notice("用品、回收或无菌准备状态失效，请暂停并求助。",true); return; }
            if(!FinishStep("观察、触碰测试及患者无痛反馈已核实")) return;
            EffectConfirmed=true;
            spot.gameObject.SetActive(false);
            BeginTimeOut();
        }

        void TestSensation()
        {
            if(HandsHoldingAnything()) return;
            for(int side=0;side<2;side++)
            {
                var hand=Side(side);
                var p=hand.palmTransform.position;
                foreach(var finger in hand.fingers)
                    if(finger && finger.fingerType==FingerEnum.index && finger.tip && Vector3.Distance(finger.tip.position,TeachingSpot)<Vector3.Distance(p,TeachingSpot))
                        p=finger.tip.position;
                if(Vector3.Distance(p,TeachingSpot)>.06f || operationSiteRoot.InverseTransformPoint(p).y<-.01f) continue;
                holdContact+=Time.deltaTime;
                if(holdContact<.14f) return;
                if(!intake.Record("S25","完成空手触碰示教点","测试")) return;
                TouchTested=true;
                Tint(spot.GetComponent<Renderer>(),Mint);
                PulseHaptic(side==0);
                ShowField();
                return;
            }
            holdContact=0;
        }

        void StopForPatient(bool distress)
        {
            string reason=distress?"X13 患者表示明显不适":"X02 患者报告疼痛";
            if(!intake.Record(StepId,reason+"，暂停操作并请求评估","异常")) return;
            stopReason=reason;
            teamCalled=false;
            if(CurrentStage==Stage.S23 && !syringeLost)
            {
                Syringe.ForceHandsRelease();
                ParkSyringe(true);
            }
            ShowField();
        }

        void HandlePatientStop(int option)
        {
            if(!teamCalled)
            {
                if(!intake.Record(StepId,"呼叫指导人员，等待团队评估","求助")) return;
                teamCalled=true;
            }
            else if(option==1)
            {
                if(!intake.Record(StepId,stopReason+"，经指导评估后安全中止本轮","中止")) return;
                trainingStopped=true;
                stopReason=null;
            }
            else
            {
                if(!intake.Record(StepId,"模拟团队已处理并复核，恢复观察与操作","纠正")) return;
                if(stopReason.StartsWith("X13")) Scenario.patientDistress=patientAbnormalDiscomfort=false;
                else if(CurrentStage==Stage.S23) Scenario.injectionPain=false;
                else Scenario.testPain=false;
                stopReason=null;
                if(CurrentStage==Stage.S23)
                {
                    if(!syringeLost) ParkSyringe(false);
                }
                else
                {
                    TouchTested=askedPatient=false;
                    Tint(spot.GetComponent<Renderer>(),Gold);
                    StartWait(Stage.S25);
                }
            }
            intake.Nurse();
            ShowField();
        }

        void ShowAnaesthesia()
        {
            if(CurrentStage==Stage.S26) { ShowTimeOut(); return; }
            string title=CurrentStage==Stage.S22?"方案读回":CurrentStage==Stage.S23?"模拟局麻":CurrentStage==Stage.S24?"锐器回收":"效果确认";
            intake.Layout(StepId+"    "+title,(int)CurrentStage-(int)Stage.S19,8,true);
            if(trainingStopped)
                intake.Content("本轮训练已安全中止","患者反馈异常，团队已接管。\n病例未完成。","本轮事件已保存。","返回大厅复盘");
            else if(stopReason!=null)
            {
                if(teamCalled) intake.Content("团队评估    ·    暂停中",stopReason+"\n护士    「指导人员已到场，请确认模拟评估结论。」",
                    "未复核前不恢复操作。","已缓解，重新评估","安全中止本轮");
                else intake.Content("请立即停手",stopReason+"\n患者    「请停一下，我不舒服。」","等待不会自动解锁，请请求指导。","呼叫指导人员");
            }
            else if(syringeLost)
                intake.Content("X06    针具去向待核实","编号    "+Syringe.name+"\n暂停操作，请护士协助处理，不可自行捡回。","结果将以异常回收记录。","请护士协助回收");
            else switch(CurrentStage)
            {
                case Stage.S22:
                    string sent=Scenario.wrongLabel?"示教液 B  /  C-B  /  V-B":LabelCode;
                    intake.Content("与护士核对模拟标签","计划    "+LabelCode+"\n标签    "+sent+"\n读回    "+labelRead+" / 3     器械    已备妥 · "+ledger[8].id,
                        "名称、浓度、剂量均为虚构代号，仅用于教学。",
                        labelRead<3?"读回"+LabelNames[labelRead]:"检查并接收","退回标签复核");
                    break;
                case Stage.S23:
                    intake.Content("持模拟注射器接触示教点","右侧托盘取用    "+Syringe.name+"\n对准上背示教点，扣扳机控制推杆。\n松开扳机暂停，完成后保持握持。",
                        "仅演示操作反馈，无真实用药参数。","请求复核方案");
                    break;
                case Stage.S24:
                    intake.Content("将模拟针具送至锐器盒","保持握持，转向右侧黄色盒盖。\n针尖对准入口，入口变绿后松开握持键。\n待回收    "+Syringe.name,
                        "触碰外壁或未松手均不计入回收。","查看投放提示");
                    break;
                case Stage.S25:
                    spot.gameObject.SetActive(DemoRemaining<=0);
                    intake.Content("观察并确认患者感受","教学倒计时    "+Mathf.CeilToInt(DemoRemaining)+" 秒        触碰测试    "+(TouchTested?"已完成":"待完成")+
                        "\n"+(askedPatient?"患者    「有触感，没有疼痛。」":TouchTested?"请询问患者的感受。":"倒计时结束后，空手轻触术区示教点。")+
                        "\n教学时间已压缩，不作为真实观察时间。","有疼痛或不适时需暂停并求助。",askedPatient?"确认效果":"询问患者感受");
                    break;
            }
            SyncBoard(StepId+"  "+title,intake.heading.text,intake.note.text);
        }
    }
}
