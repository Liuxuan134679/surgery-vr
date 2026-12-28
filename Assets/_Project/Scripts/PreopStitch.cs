using System.Collections.Generic;
using System.Linq;
using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        public enum StitchAction { Verify, Pick, Entry, Through, Exit, Draw, Pull, LoopA, LoopB, LoopC, Tighten, Recycle, Park, Cut, Done }
        public StitchAction StitchStep { get; private set; }
        public Grabbable Holder { get; private set; }
        public Grabbable Scissors { get; private set; }
        public int SkinDone=>skin.Count(s=>s.valid);
        public int NeedleCount=>needles.Count;
        public int ReturnedCount=>needles.Count(n=>n.returned);
        public int StitchIndex { get; private set; }
        public bool DeepDone=>deepDone;
        public bool StitchBlocked=>stitchError!=null;
        public Vector3 HolderTip=>Holder.transform.TransformPoint(-.069f,0,0);
        public Vector3 SutureTip=>needle.tip.position;
        public Vector3 NeedlePad=>FieldTray+new Vector3(0,.028f,.135f);
        public Vector3 CutTarget=>tail.position;
        public Transform ShearsPivot=>shearJaws.transform;
        bool Deep=>StitchIndex<0;
        string PositionName=>Deep?"深层 1":"表层 "+(StitchIndex+1);
        bool AllStitchesValid=>(!deepRequired || deepDone) && SkinDone==3 && needles.Count==ReturnedCount &&
            skin.All(s=>s.valid && s.knot && s.knot.gameObject.activeSelf && s.thread && s.thread.enabled);
        sealed class NeedleUse
        {
            public string id;
            public Transform model,tip;
            public bool returned,assisted;
        }
        sealed class Stitch
        {
            public bool valid;
            public Transform pad,knot;
            public LineRenderer thread;
        }
        readonly Stitch[] skin={new Stitch(),new Stitch(),new Stitch()};
        readonly Stitch deep=new Stitch();
        readonly List<NeedleUse> needles=new List<NeedleUse>();
        NeedleUse needle;
        Stitch Working=>Deep?deep:skin[StitchIndex];
        string stitchError;
        bool lostInstrument,needleClamped,tailAligned;
        Hand workingHand;
        SkinnedMeshRenderer shearJaws;

        void BeginStitch(int position)
        {
            StitchIndex=position;
            CurrentStage=Deep?Stage.S41:Stage.S42;
            StitchStep=StitchAction.Verify;
            if(!Holder) SetupClosureTools();
            DisplayEdges();
            ActiveTool=null;
            needle=null;
            needleClamped=pinchArmed=false;
            workingHand=null;
            holdContact=outsideTime=0;
            stitchError=null;
            MarkStitch();
            ShowClosure();
        }

        void SetupClosureTools()
        {
            EnableSharpsSlot();
            Holder=NewPart(4,FieldTray+Vector3.up*.04f,new Vector3(.086f,.025f,.055f));
            Holder.GetComponent<BoxCollider>().center=new Vector3(.025f,0,0);
            Prop(Holder.transform,"GripIndicator",HolderTip,new Vector3(.008f,.006f,.007f),Blue,PrimitiveType.Sphere);
            var root=new GameObject(ledger[3].id);
            root.SetActive(false);
            root.transform.SetParent(fieldStand,false);
            shearJaws=new GameObject("TriggerJaws").AddComponent<SkinnedMeshRenderer>();
            shearJaws.transform.SetParent(root.transform,false);
            shearJaws.sharedMesh=intake.scissorsTrainingMesh;
            shearJaws.sharedMaterials=ledger[3].source.GetComponentInChildren<MeshRenderer>(true).sharedMaterials;
            shearJaws.localBounds=shearJaws.sharedMesh.bounds;
            shearJaws.transform.localPosition=-shearJaws.localBounds.center;
            Scissors=PreparationBench.Grab(root,new Vector3(.096f,.025f,.058f));
            Scissors.GetComponent<BoxCollider>().center=new Vector3(.03f,0,0);
            root.AddComponent<HallTool>().jaws=shearJaws;
            BuildEdges();
        }

        void IssueNeedle()
        {
            string id=ledger[7].id+(needles.Count==0?"":"-N"+(needles.Count+1));
            if(!intake.Record(StepId,PositionName+" 核对 "+MaterialCode+"，接收 "+id,needles.Count==0?"领用":"补入")) return;
            CreateNeedle(id);
            ActivateInstrument(Holder);
            NextAction(StitchAction.Pick);
        }

        void CreateNeedle(string id)
        {
            var source=ledger[7].source.GetComponentInChildren<MeshFilter>(true);
            var model=new GameObject(id).transform;
            model.SetParent(fieldStand,false);
            model.position=NeedlePad;
            var arc=new GameObject("Arc").transform;
            arc.SetParent(model,false);
            // StitchesNeedle 的原点在弧底，负 Z 端为针尖。夹持弧底，让实际尖端和判定点重合。
            var tipLocal=new Vector3(0,.0196f,-.0263f);
            arc.localRotation=Quaternion.FromToRotation(tipLocal,Vector3.forward);
            arc.gameObject.AddComponent<MeshFilter>().sharedMesh=source.sharedMesh;
            arc.gameObject.AddComponent<MeshRenderer>().sharedMaterials=source.GetComponent<MeshRenderer>().sharedMaterials;
            var tip=Prop(model,"Tip",arc.TransformPoint(tipLocal),Vector3.one*.005f,Mint,PrimitiveType.Sphere);
            needle=new NeedleUse{id=id,model=model,tip=tip};
            needles.Add(needle);
        }

        void ActivateInstrument(Grabbable tool)
        {
            ActiveTool=tool;
            tool.gameObject.SetActive(true);
            Put(tool,FieldTray+Vector3.up*.04f,Quaternion.identity);
            workingHand=null;
            pinchArmed=tailAligned=false;
            outsideTime=0;
        }

        void NextAction(StitchAction next)
        {
            StitchStep=next;
            holdContact=0;
            if(!Deep)
            {
                if(next==StitchAction.Entry) CurrentStage=Stage.S43;
                if(next==StitchAction.Pull) CurrentStage=Stage.S44;
                if(next==StitchAction.Done) CurrentStage=Stage.S45;
            }
            MarkStitch();
            ShowClosure();
        }

        void UpdateStitch()
        {
            if(!ActiveTool || StitchBlocked) return;
            var hand=Holding(ActiveTool);
            if(hand!=workingHand) { workingHand=hand; pinchArmed=false; holdContact=0; }
            bool off=!ActiveTool.IsHeld() && !ActiveTool.beingGrabbed && !OnTray(ActiveTool);
            outsideTime=off?outsideTime+Time.deltaTime:0;
            if(off && (outsideTime>.32f || ActiveTool.transform.position.y<FieldTray.y-.08f))
            {
                FailStitch("X06 器械掉落 "+ActiveTool.name,true);
                return;
            }
            float squeeze=hand?hand.GetSqueezeAxis():0;
            if(hand && squeeze<.23f) pinchArmed=true;
            if(StitchStep==StitchAction.Cut) { UpdateShears(hand,squeeze); return; }
            if(StitchStep==StitchAction.Pick)
            {
                if(!hand || !pinchArmed || squeeze<.67f) return;
                pinchArmed=false;
                if(Vector3.Distance(HolderTip,NeedlePad)>.021f)
                { intake.Notice("夹持点未对准，请先松开扳机。",true); return; }
                if(!intake.Record(StepId,PositionName+" 持针器夹稳 "+needle.id,Deep?"夹持":"完成")) return;
                needle.model.SetParent(Holder.transform,true);
                needle.model.localPosition=new Vector3(-.069f,0,0);
                needle.model.localRotation=Quaternion.Euler(0,-90,0);
                needleClamped=true;
                PulseHaptic(hand.left);
                NextAction(StitchAction.Entry);
                return;
            }
            if(!needleClamped) return;
            bool overSlot=StitchStep==StitchAction.Recycle && AtNeedleSlot();
            if(StitchStep==StitchAction.Recycle) Tint(slotHint.GetComponent<Renderer>(),overSlot?Mint:Gold);
            if(!hand || squeeze<.27f)
            {
                if(hand && overSlot)
                {
                    if(!intake.Record(StepId,PositionName+" 回收 "+needle.id,"锐器回收")) return;
                    ReturnNeedle(false);
                    NextAction(StitchAction.Park);
                }
                else FailStitch("X06 教学针脱落或误投 "+needle.id);
                return;
            }
            if(StitchStep==StitchAction.Recycle) return;
            UpdateSuturePath(hand);
        }

        bool AtNeedleSlot()
        {
            var d=sharpsSlot.InverseTransformDirection(HolderTip-ReturnSlot);
            return Mathf.Abs(d.x)<.076f && Mathf.Abs(d.z)<.045f && d.y>.005f && d.y<.095f;
        }

        void ReturnNeedle(bool assisted)
        {
            needleClamped=false;
            needle.assisted=assisted;
            needle.returned=true;
            needle.model.SetParent(sharpsSlot,true);
            needle.model.position=ReturnSlot;
            needle.model.gameObject.SetActive(false);
            Tint(slotHint.GetComponent<Renderer>(),Gold);
        }

        void UpdateShears(Hand hand,float squeeze)
        {
            if(!hand) return;
            bool aligned=InstrumentDrills.InBlades(ShearsPivot,CutTarget,patch.up);
            if(tailAligned!=aligned)
            {
                tailAligned=aligned;
                Tint(tail.GetComponent<Renderer>(),aligned?Mint:Gold);
            }
            if(!pinchArmed || squeeze<.67f) return;
            pinchArmed=false;
            if(!aligned)
            {
                if(InstrumentDrills.InBlades(ShearsPivot,ConnectionPoint,patch.right))
                    FailStitch("X11 误剪本针连接线");
                else intake.Notice("未剪到本针线尾，请张开剪刀重新对准。",true);
                return;
            }
            if(!needle.returned || !Working.knot.gameObject.activeSelf || Working.valid) return;
            if(!intake.Record(StepId,PositionName+" 线结与对合已检查，剪断线尾 "+needle.id,Deep?"剪线":"完成")) return;
            tail.gameObject.SetActive(false);
            Working.valid=true;
            PulseHaptic(hand.left);
            DisplayEdges();
            NextAction(StitchAction.Done);
        }

        void FailStitch(string reason,bool tool=false)
        {
            if(!intake.Record(StepId,PositionName+" "+reason,"异常")) return;
            stitchError=reason;
            lostInstrument=tool;
            if(needleClamped)
            {
                needle.model.SetParent(fieldStand,true);
                needle.model.gameObject.SetActive(false);
                needleClamped=false;
            }
            if(tool) ActiveTool.gameObject.SetActive(false);
            ShowClosure();
        }

        void CorrectStitch()
        {
            bool keepKnot=StitchStep>=StitchAction.Recycle && !stitchError.StartsWith("X11");
            string action=lostInstrument?"护士隔离 "+ActiveTool.name+"，补发 "+ActiveTool.name+"R":"护士协助复核";
            if(!needle.returned && StitchStep!=StitchAction.Pick) action+="，隔离回收 "+needle.id;
            if(!intake.Record(StepId,PositionName+" "+action+(keepKnot?"，保留线结":"，本针重练"),"纠正")) return;
            if(!needle.returned && StitchStep!=StitchAction.Pick) ReturnNeedle(true);
            if(lostInstrument)
            {
                int index=ActiveTool==Holder?4:3;
                Renew(index);
                ActiveTool.name=ledger[index].id;
                ActivateInstrument(ActiveTool);
            }
            lostInstrument=false;
            stitchError=null;
            intake.Nurse();
            if(keepKnot)
            {
                if(StitchStep==StitchAction.Recycle) NextAction(StitchAction.Park);
                else ShowClosure();
                return;
            }
            if(StitchStep==StitchAction.Pick) { ShowClosure(); return; }
            ActiveTool.gameObject.SetActive(false);
            ClearStitch(Working);
            BeginStitch(StitchIndex);
        }

        void ChooseStitch(int option)
        {
            if(CurrentStage==Stage.S41 && !deepRequired) { SkipDeep(); return; }
            if(StitchBlocked) { CorrectStitch(); return; }
            if(StitchStep==StitchAction.Verify) { IssueNeedle(); return; }
            if(!AtBedToolHome || ActiveTool.body.velocity.sqrMagnitude>.01f)
            { intake.Notice("请把器械放回床旁台，等待放稳。",true); return; }
            if(StitchStep==StitchAction.Park && needle.returned)
            {
                if(!intake.Record(StepId,PositionName+" 持针器归位，换取剪刀 "+Scissors.name,"交接")) return;
                Holder.gameObject.SetActive(false);
                ActivateInstrument(Scissors);
                NextAction(StitchAction.Cut);
                return;
            }
            if(StitchStep!=StitchAction.Done || !Working.valid || !needle.returned)
            { intake.Notice("请按提示完成当前动作，未完成针位不能跳过。",true); return; }
            if(!FinishStep(PositionName+" 逐针复核通过 "+needle.id)) return;
            Scissors.gameObject.SetActive(false);
            if(Deep) { deepDone=true; deep.knot.gameObject.SetActive(false); deep.thread.enabled=false; }
            for(int i=0;i<skin.Length;i++) if(!skin[i].valid) { BeginStitch(i); return; }
            BeginReview();
        }
    }
}
