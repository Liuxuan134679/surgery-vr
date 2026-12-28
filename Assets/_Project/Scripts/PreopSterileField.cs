using System;
using System.Linq;
using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    [Serializable]
    public sealed class FieldScenario
    {
        [Tooltip("示教标记顺序。每三个点换一枚拭子，使用 1–6 各一次。")]
        public int[] wipeOrder={1,2,3,4,5,6};
        [Min(.5f)] public float dryDemoSeconds=5, observeDemoSeconds=4;
        [Tooltip("仅使用虚构标识，不填临床用药数值。")]
        public string agent="示教液 A", strength="C-A", amount="V-A";
        [Header("可选异常 · 默认关闭")]
        public bool pooling, wrongLabel, injectionPain, testPain, patientDistress;
        public bool Valid=>wipeOrder!=null && wipeOrder.Length==6 && wipeOrder.Distinct().Count()==6
            && wipeOrder.All(n=>n>=1 && n<=6) && dryDemoSeconds>=.5f && dryDemoSeconds<=600
            && observeDemoSeconds>=.5f && observeDemoSeconds<=600
            && !string.IsNullOrWhiteSpace(agent) && !string.IsNullOrWhiteSpace(strength) && !string.IsNullOrWhiteSpace(amount);
    }

    public sealed partial class PreopCheck
    {
        public bool InField=>CurrentStage>=Stage.S19 && CurrentStage<=Stage.S26;
        FieldScenario Scenario=>intake.field;
        public Grabbable Forceps { get; private set; }
        public Grabbable FoldedDrape { get; private set; }
        public int Wiped { get; private set; }
        public int SwabsReturned { get; private set; }
        public bool SwabHeld { get; private set; }
        public bool DrapePlaced { get; private set; }
        public float DemoRemaining { get; private set; }
        public Transform ExpandedDrape { get; private set; }
        public Vector3 FieldTray=>fieldStand.position+Vector3.up*.867f;
        public Vector3 SwabHome=>FieldTray+new Vector3(0,.039f,.127f);
        public Vector3 SwabBin=>FieldTray+new Vector3(0,.045f,-.125f);
        public Vector3 WipeTarget=>wipeDots[Scenario.wipeOrder[Wiped]-1].transform.position;
        public Vector3 ForcepsTip=>Forceps.transform.TransformPoint(-.104f,0,0);
        readonly Renderer[] wipeDots=new Renderer[6];
        Transform fieldStand,swab,spot,pool;
        GameObject swabStation;
        Hand squeezingHand;
        bool pinchArmed,swabLost,forcepsLost,drapeLost,drapeAligned;
        int secondsShown;
        float holdContact;
        string StepId=>CurrentStage.ToString();
        bool UsedSwab=>Wiped==(SwabsReturned+1)*3;

        void BeginField()
        {
            if(!S19Ready || HandsHoldingAnything()) { intake.Notice("请放下器械，并核实首次核查和用品。",true); return; }
            if(!intake.forcepsTrainingMesh || Scenario==null || !Scenario.Valid)
            { intake.Notice("请检查示教镊子、标记顺序、教学时长与标签配置。",true); return; }
            if(!intake.Record("S19","床旁接收镊子 "+ledger[2].id+"，开始术区覆盖示教","流程")) return;
            CurrentStage=Stage.S19;
            SetupFieldStand();
            CreateSwabStation();
            ShowField();
            Checkpoint(4);
        }

        void SetupFieldStand()
        {
            // 降低近距离白色示教区与金属器械的过曝。
            surgicalSpotLight.intensity=.8f;
            markerPen.gameObject.SetActive(false);
            markerPen.home.parent.gameObject.SetActive(false);
            fieldStand=coverHome.parent;
            fieldStand.position=intake.bedsideStand.position+new Vector3(.27f,0,-.36f);
            ledger[2].item.gameObject.SetActive(false);
            Forceps=CreateForceps();
        }

        void CreateSwabStation()
        {
            swabStation=new GameObject("SwabStation");
            swabStation.transform.SetParent(fieldStand,false);
            var station=swabStation.transform;
            Disc(station,"CleanSwab",SwabHome-Vector3.up*.034f,.099f,Blue);
            prepBench.Label(station,"新拭子",.093f,new Vector3(-.087f,.874f,.127f),90);
            Disc(station,"SwabReturn",SwabBin-Vector3.up*.04f,.115f,Navy,"回收");
            swab=Prop(station,"Swab",SwabHome,Vector3.one*.036f,Color.white,PrimitiveType.Sphere);
            for(int i=0;i<6;i++)
            {
                int column=i/3;
                float x=column==0?-.043f:.043f, z=(i%3-1)*.052f;
                var dot=Disc(operationSiteRoot,"Coverage"+(i+1),SitePoint(x,z,.002f),.039f,Navy);
                wipeDots[i]=dot.GetComponent<Renderer>();
            }
            pool=Prop(operationSiteRoot,"SimulatedPool",SitePoint(.071f,-.061f,.004f),new Vector3(.034f,.006f,.056f),Blue,PrimitiveType.Sphere);
            pool.gameObject.SetActive(false);
            spot=Disc(operationSiteRoot,"TrainingTarget",SitePoint(0,0,.002f),.046f,Gold);
            spot.gameObject.SetActive(false);
        }

        Vector3 SitePoint(float x,float z,float extra)=>operationSiteRoot.TransformPoint(x,SurfaceHeight(x,z)+extra,z);
        Transform Prop(Transform parent,string name,Vector3 at,Vector3 size,Color color,PrimitiveType type=PrimitiveType.Cube)
        {
            var obj=prepBench.Shape(name,Vector3.zero,size,color,type).transform;
            obj.SetParent(parent,false);
            obj.position=at;
            return obj;
        }

        Transform Disc(Transform parent,string name,Vector3 at,float width,Color color,string label=null)
        {
            var obj=Prop(parent,name,at,new Vector3(width,.0015f,width),color,PrimitiveType.Cylinder);
            if(label!=null) prepBench.Label(obj,label,width*.9f,new Vector3(0,.002f,0),90);
            return obj;
        }

        Grabbable CreateForceps()
        {
            var go=new GameObject(ledger[2].id);
            go.SetActive(false);
            go.transform.SetParent(fieldStand,false);
            go.transform.position=FieldTray+Vector3.up*.04f;
            var jaw=new GameObject("TriggerJaws").AddComponent<SkinnedMeshRenderer>();
            jaw.transform.SetParent(go.transform,false);
            jaw.sharedMesh=intake.forcepsTrainingMesh;
            jaw.sharedMaterials=ledger[2].source.GetComponentInChildren<MeshRenderer>(true).sharedMaterials;
            jaw.localBounds=jaw.sharedMesh.bounds;
            jaw.transform.localPosition=-jaw.localBounds.center;
            jaw.SetBlendShapeWeight(0,100);
            var grab=PreparationBench.Grab(go,new Vector3(.164f,.024f,.027f));
            go.AddComponent<HallTool>().jaws=jaw;
            go.SetActive(true);
            return grab;
        }

        static Hand Holding(Grabbable item)
        {
            if(!item || !item.isActiveAndEnabled || !item.IsHeld() || item.beingGrabbed) return null;
            var hands=item.GetHeldBy();
            return hands.Count>0?hands[0]:null;
        }

        bool OnTray(Grabbable item)
        {
            var d=item.transform.position-FieldTray;
            return Mathf.Abs(d.x)<.15f && Mathf.Abs(d.z)<.215f && d.y>-.025f && d.y<.10f;
        }

        void UpdateField()
        {
            if(intake.Busy || suspendedPrep || movingPrep || trainingStopped)
            {
                pinchArmed=pushArmed=false;
                holdContact=0;
                return;
            }
            if(stopReason!=null) return;
            if((CurrentStage==Stage.S23 || CurrentStage==Stage.S25) && (Scenario.patientDistress || patientAbnormalDiscomfort))
            { StopForPatient(true); return; }
            if(CurrentStage==Stage.S26) { UpdateTimeOut(); return; }
            if(!HandsHoldingAnything() && !AllSignInItemsValid) { SuspendPreparation(); return; }
            if(CurrentStage==Stage.S19) UpdateWipe();
            else if(CurrentStage==Stage.S20 || CurrentStage==Stage.S25) UpdateWait();
            else if(CurrentStage==Stage.S21) UpdateDrape();
            else if(CurrentStage==Stage.S23 || CurrentStage==Stage.S24) UpdateSyringe();
        }

        void UpdateWipe()
        {
            if(forcepsLost) return;
            var hand=Holding(Forceps);
            if(!hand && !Forceps.beingGrabbed && !Forceps.IsHeld() && Forceps.transform.position.y<FieldTray.y-.075f)
            {
                if(!intake.Record("S19","X06 镊子掉落，隔离 "+Forceps.name,"异常")) return;
                forcepsLost=true;
                Forceps.isGrabbable=false;
                if(SwabHeld) LoseSwab();
                ShowField();
                return;
            }
            if(swabLost || SwabsReturned==2) return;
            if(hand!=squeezingHand)
            {
                squeezingHand=hand;
                pinchArmed=false;
                holdContact=0;
            }
            float squeeze=hand?hand.GetSqueezeAxis():0;
            Vector3 tip=ForcepsTip;
            if(!SwabHeld)
            {
                if(!hand) return;
                if(squeeze<.22f) pinchArmed=true;
                if(!pinchArmed || squeeze<.70f) return;
                pinchArmed=false;
                if(Vector3.Distance(tip,SwabHome)>.029f)
                { intake.Notice("镊尖未对准。松开扳机，贴近白色拭子再夹取。",true); return; }
                SwabHeld=true;
                swab.SetParent(Forceps.transform,true);
                swab.position=tip;
                PulseHaptic(hand.left);
                ShowField();
            }
            if(!hand || squeeze<.3f)
            {
                bool returned=hand && Vector3.Distance(tip,SwabBin)<.078f;
                if(!returned || !UsedSwab)
                {
                    intake.Record("S19",returned?"提前交回拭子，需换新":"X04 拭子脱落，隔离并更换","异常");
                    LoseSwab();
                }
                else if(intake.Record("S19","本组覆盖完成，交回拭子 "+(SwabsReturned+1),"回收"))
                {
                    SwabsReturned++;
                    ResetSwab();
                }
                ShowField();
                return;
            }
            var local=operationSiteRoot.InverseTransformPoint(tip);
            float height=local.y-SurfaceHeight(local.x,local.z);
            bool contact=height>=-.006f && height<=.031f && Mathf.Abs(local.x)<.092f && Mathf.Abs(local.z)<.1f;
            if(UsedSwab)
            {
                if(!contact) leftSurface=true;
                else if(leftSurface)
                {
                    if(!intake.Record("S19","X04 已用拭子再次接触术区，本组须重新覆盖","异常")) return;
                    Wiped=SwabsReturned*3;
                    LoseSwab();
                    ShowField();
                }
                return;
            }
            if(!contact || Vector3.Distance(tip,WipeTarget)>.033f) { holdContact=0; return; }
            holdContact+=Time.deltaTime;
            if(holdContact<.065f) return;
            holdContact=0;
            Wiped++;
            leftSurface=false;
            PulseHaptic(hand.left);
            if(UsedSwab) Tint(swab.GetComponent<Renderer>(),Gold);
            ShowField();
        }
        bool leftSurface;

        void LoseSwab()
        {
            if(UsedSwab) Wiped=SwabsReturned*3;
            SwabHeld=false;
            swabLost=true;
            swab.SetParent(swabStation.transform,true);
            swab.gameObject.SetActive(false);
        }

        void ResetSwab()
        {
            swabLost=SwabHeld=pinchArmed=false;
            swab.SetParent(swabStation.transform,true);
            swab.position=SwabHome;
            swab.gameObject.SetActive(SwabsReturned<2);
            Tint(swab.GetComponent<Renderer>(),Color.white);
        }

        void ChooseField(int option)
        {
            if(intake.Busy || movingPrep || suspendedPrep) return;
            if(trainingStopped) { intake.rig.ReturnToHall(); return; }
            if(stopReason!=null) { HandlePatientStop(option); return; }
            if(HandsHoldingAnything()) { intake.Notice("请先放下手中物品。",true); return; }
            if(!AllSignInItemsValid) { SuspendPreparation(); return; }
            if(CurrentStage==Stage.S26) { ChooseTimeOut(option); return; }
            if(!S19Ready) { intake.Notice("用品或首次核查条件失效，禁止继续。",true); return; }
            switch(CurrentStage)
            {
                case Stage.S19:
                    if(swabLost || forcepsLost)
                    {
                        string next=forcepsLost?Forceps.name+"R":Forceps.name;
                        if(!intake.Record("S19","护士更换失效物品，使用 "+next+"，保留已确认覆盖区","纠正")) return;
                        if(forcepsLost)
                        {
                            Isolate(ledger[2]);
                            Forceps.name=ledger[2].id=ledger[2].item.name=next;
                            Put(Forceps,FieldTray+Vector3.up*.04f,Quaternion.identity);
                            forcepsLost=false;
                        }
                        ResetSwab();
                        intake.Nurse();
                        ShowField();
                        return;
                    }
                    if(SwabsReturned!=2 || !OnTray(Forceps))
                    { intake.Notice("完成两组覆盖，交回拭子并将镊子放回床旁台。",true); return; }
                    if(!FinishStep("两组标记已覆盖，拭子已回收，镊子交回 "+Forceps.name)) return;
                    swabStation.SetActive(false);
                    Forceps.gameObject.SetActive(false);
                    ledger[2].item.gameObject.SetActive(true);
                    StartWait(Stage.S20);
                    break;
                case Stage.S20:
                    if(option==1)
                    {
                        if(!Scenario.pooling) { intake.Notice("护士    「周围材料未见积液提示。」"); return; }
                        if(!intake.Record("S20","X05 护士处理模拟积液并更换材料，重新观察","纠正")) return;
                        Scenario.pooling=false;
                        StartWait(Stage.S20);
                        return;
                    }
                    if(DemoRemaining>0 || Scenario.pooling)
                    {
                        if(intake.Record("S20","X05 干燥等待未结束或存在积液","错误"))
                            intake.Notice(Scenario.pooling?"存在积液，请护士协助。":"教学等待尚未结束。",true);
                        return;
                    }
                    if(!FinishStep("已检查表面干燥及周边积液")) return;
                    StartDrape();
                    break;
                case Stage.S21:
                    if(Scenario.pooling) { ReturnToDry(); return; }
                    if(drapeLost)
                    {
                        if(!intake.Record("S21","护士更换无菌巾，原件隔离","纠正")) return;
                        drapeLost=false;
                        FoldedDrape.gameObject.SetActive(true);
                        Put(FoldedDrape,FieldTray+Vector3.up*.035f,Quaternion.identity);
                        ShowField();
                        return;
                    }
                    if(!DrapePlaced) { intake.Notice("请单手抓取折巾，正面朝上，对齐术区上方的圆环。",true); return; }
                    if(!FinishStep("术区窗口可见，铺巾已确认")) return;
                    CurrentStage=Stage.S22;
                    ShowField();
                    break;
                default: ChooseAnaesthesia(option); break;
            }
        }

        bool FinishStep(string message)
        {
            if(!intake.Record(StepId,message,"完成")) return false;
            intake.Nurse();
            return true;
        }

        void StartWait(Stage next)
        {
            CurrentStage=next;
            DemoRemaining=next==Stage.S20?Scenario.dryDemoSeconds:Scenario.observeDemoSeconds;
            secondsShown=-1;
            holdContact=0;
            ShowField();
        }

        void UpdateWait()
        {
            DemoRemaining=Mathf.Max(0,DemoRemaining-Time.deltaTime);
            int secs=Mathf.CeilToInt(DemoRemaining);
            if(secondsShown!=secs || (CurrentStage==Stage.S20 && pool.gameObject.activeSelf!=Scenario.pooling))
            {
                secondsShown=secs;
                ShowField();
            }
            if(CurrentStage==Stage.S25 && DemoRemaining<=0 && !TouchTested) TestSensation();
        }

        void ShowField()
        {
            if(suspendedPrep) return;
            if(CurrentStage>=Stage.S22) { ShowAnaesthesia(); return; }
            switch(CurrentStage)
            {
                case Stage.S19:
                    for(int i=0;i<6;i++)
                    {
                        int rank=Array.IndexOf(Scenario.wipeOrder,i+1);
                        Tint(wipeDots[i],rank<Wiped?Mint:rank==Wiped && !UsedSwab?Gold:Navy);
                    }
                    intake.Layout("S19    术区覆盖",0,8,true);
                    bool lost=swabLost || forcepsLost;
                    string hint=lost?"停止使用异常物品，请护士更换。":SwabsReturned==2?"将镊子放回右侧备品台。":
                        UsedSwab?"抬离术区，移到深色回收区，松扳机。":SwabHeld?"保持扳机，沿金色标记依次轻触。":"握住镊子，张开镊尖，对准白色拭子再扣扳机。";
                    intake.Content("皮肤消毒    ·    示教覆盖",
                        "已覆盖    "+Wiped+" / 6        已交回    "+SwabsReturned+" / 2\n每组 3 个示教点，使用独立拭子。\n"+hint,
                        Guided?"金色为当前目标，绿色为已覆盖。示教顺序待审核。":"请按示教顺序完成覆盖。",lost?"请护士更换":"核对覆盖与回收");
                    break;
                case Stage.S20:
                    intake.Layout("S20    干燥与积液",1,8,true);
                    pool.gameObject.SetActive(Scenario.pooling);
                    foreach(var dot in wipeDots) Tint(dot,Color.Lerp(new Color(.46f,.69f,.64f),Blue,DemoRemaining/Scenario.dryDemoSeconds));
                    intake.Content("检查术区与周围材料","教学倒计时    "+Mathf.CeilToInt(DemoRemaining)+" 秒\n表面    "+(DemoRemaining>0?"仍在等待":"模拟干燥")+
                        "        周边    "+(Scenario.pooling?"存在积液提示":"未见积液")+"\n请查看术区，核对后再铺巾。",
                        "教学时间已压缩，不作为真实等待时间。","确认干燥无积液","请护士处理积液");
                    break;
                case Stage.S21:
                    intake.Layout("S21    无菌铺巾",2,8,true);
                    intake.Content(drapeLost?"无菌巾已隔离":DrapePlaced?"检查术区窗口":"单手抓取无菌巾",
                        drapeLost?"发生掉落或越界，需要更换。":DrapePlaced?"已自动展开。检查开口、方向及周边遮盖。\n确认标记线与示教区清晰可见。":"从右侧台面拿起折巾，白条朝上。\n对齐金色圆环，保持片刻，自动展开。\n下身隐私盖布保持原位。",
                        "开口应露出操作区域。",drapeLost?"请护士换巾":"确认术区窗口");
                    break;
            }
            SyncBoard(intake.stageLabel.text,intake.heading.text,intake.note.text);
        }
    }
}
