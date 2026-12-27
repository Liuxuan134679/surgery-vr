using Autohand;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        Transform sutures,tail;
        readonly Transform[] edgeMarks=new Transform[3];
        float lane=>Deep?0:(StitchIndex-1)*.020f;
        static readonly Color ThreadColor=new Color(.09f,.13f,.29f);
        static readonly Color SkinColor=new Color(.91f,.69f,.54f);
        public Vector3 ConnectionPoint=>sutures.TransformPoint(-.009f,.025f,lane);

        // 仅用于 VR 教学。相邻目标分开判定，针尖必须随夹具实际移至下一处。
        static readonly Vector3[] PathOffsets={
            new Vector3(-.022f,.025f,0), new Vector3(0,.017f,0), new Vector3(.022f,.025f,0),
            new Vector3(.032f,.059f,0), new Vector3(.032f,.096f,0),
            new Vector3(0,.088f,.031f),new Vector3(-.032f,.088f,0),new Vector3(0,.088f,-.031f),
            new Vector3(.012f,.042f,0)
        };
        public Vector3 StitchTarget
        {
            get
            {
                if(StitchStep==StitchAction.Pick) return NeedlePad;
                if(StitchStep==StitchAction.Recycle) return ReturnSlot+Vector3.up*.054f;
                if(StitchStep==StitchAction.Cut) return CutTarget;
                int i=(int)StitchStep-(int)StitchAction.Entry;
                return sutures.TransformPoint(PathOffsets[i]+Vector3.forward*lane);
            }
        }

        void BuildEdges()
        {
            sutures=new GameObject("ClosurePractice").transform;
            sutures.SetParent(patch,false);
            sutures.SetParent(closureAnchor,true);
            for(int i=-1;i<3;i++)
            {
                var row=i<0?deep:skin[i];
                float z=i<0?0:(i-1)*.020f;
                string name=i<0?"Deep":"Skin"+(i+1);
                row.thread=new GameObject(name+"Thread").AddComponent<LineRenderer>();
                row.thread.transform.SetParent(sutures,false);
                row.thread.sharedMaterial=prepMaterial;
                row.thread.useWorldSpace=false;
                row.thread.widthMultiplier=.0017f;
                row.thread.numCornerVertices=4;
                row.thread.numCapVertices=3;
                Tint(row.thread,ThreadColor);
                row.knot=Prop(sutures,name+"Knot",sutures.TransformPoint(.009f,.026f,z),
                    new Vector3(.006f,.005f,.005f),ThreadColor,PrimitiveType.Sphere);
                if(i>=0)
                {
                    row.pad=Prop(sutures,name+"Edges",sutures.TransformPoint(0,.016f,z),new Vector3(.055f,.012f,.020f),SkinColor);
                    edgeMarks[i]=Disc(sutures,name+"Review",sutures.TransformPoint(-.039f,.023f,z),.014f,Blue);
                    edgeMarks[i].gameObject.SetActive(false);
                }
                ClearStitch(row);
            }
            tail=Prop(sutures,"CurrentTail",sutures.position,new Vector3(.0025f,.031f,.0025f),Gold,PrimitiveType.Cylinder);
            tail.gameObject.SetActive(false);
        }

        void ClearStitch(Stitch row)
        {
            row.valid=false;
            row.knot.gameObject.SetActive(false);
            row.thread.positionCount=0;
            row.thread.enabled=false;
            if(row.pad) row.pad.gameObject.SetActive(false);
            if(tail) tail.gameObject.SetActive(false);
        }

        void DisplayEdges()
        {
            exposed.gameObject.SetActive(SkinDone<3 || currentFault==EdgeFault.Gap);
            for(int i=0;i<skin.Length;i++)
            {
                var row=skin[i];
                bool bad=currentFault!=EdgeFault.None && i==faultIndex;
                bool checkedEdge=(inspected & (1<<i))!=0;
                edgeMarks[i].gameObject.SetActive(CurrentStage==Stage.S46);
                Tint(edgeMarks[i].GetComponent<Renderer>(),bad?Red:checkedEdge?Mint:Blue);
                row.pad.localScale=new Vector3(.055f,bad && currentFault==EdgeFault.Tight?.004f:.012f,
                    bad && currentFault==EdgeFault.Gap?.012f:.020f);
                Tint(row.pad.GetComponent<Renderer>(),bad?new Color(.88f,.37f,.34f):SkinColor);
            }
        }

        void MarkStitch()
        {
            bool show=StitchStep>=StitchAction.Pick && StitchStep<=StitchAction.Recycle || StitchStep==StitchAction.Cut;
            guide.gameObject.SetActive(show);
            if(!show) return;
            guide.rotation=StitchStep==StitchAction.Pick || StitchStep==StitchAction.Recycle?Quaternion.identity:sutures.rotation;
            guide.position=StitchTarget;
        }

        void DrawThread()
        {
            var line=Working.thread;
            if(StitchStep==StitchAction.Entry) return;
            line.enabled=true;
            var offset=Vector3.forward*lane;
            var end=sutures.InverseTransformPoint(SutureTip);
            int count=(int)StitchStep-(int)StitchAction.Entry;
            line.positionCount=count+1;
            for(int i=0;i<count;i++) line.SetPosition(i,PathOffsets[i]+offset);
            line.SetPosition(count,end);
        }

        void TieOff()
        {
            var row=Working;
            if(row.pad) row.pad.gameObject.SetActive(true);
            row.knot.gameObject.SetActive(true);
            row.thread.enabled=true;
            row.thread.positionCount=4;
            row.thread.SetPosition(0,new Vector3(-.022f,.022f,lane));
            row.thread.SetPosition(1,new Vector3(-.012f,.025f,lane));
            row.thread.SetPosition(2,new Vector3(.011f,.025f,lane));
            row.thread.SetPosition(3,new Vector3(.022f,.022f,lane));
            tail.localPosition=new Vector3(.009f,.057f,lane);
            tail.gameObject.SetActive(true);
            Tint(tail.GetComponent<Renderer>(),Gold);
        }

        void UpdateSuturePath(Hand hand)
        {
            DrawThread();
            var tip=SutureTip;
            var local=sutures.InverseTransformPoint(tip);
            bool inWindow=Mathf.Abs(local.x)<.068f && Mathf.Abs(local.z)<.074f;
            if(inWindow && local.y<-.004f)
            { FailStitch("X11 针路超出示教层"); return; }
            if(StitchStep==StitchAction.Through && Vector3.Distance(local,PathOffsets[2]+Vector3.forward*lane)<.010f)
            { FailStitch("X11 跳过针路中点"); return; }
            if(StitchStep==StitchAction.Exit && Vector3.Distance(local,PathOffsets[0]+Vector3.forward*lane)<.009f)
            { FailStitch("X11 返回同侧"); return; }
            if(StitchStep>=StitchAction.LoopA && StitchStep<StitchAction.Tighten &&
                Vector3.Distance(local,PathOffsets[8]+Vector3.forward*lane)<.014f)
            { FailStitch("X11 绕结未完成便收紧"); return; }
            float tolerance=StitchStep<=StitchAction.Exit?.011f:.018f;
            if(Vector3.Distance(tip,StitchTarget)>tolerance) { holdContact=0; return; }
            holdContact+=Time.deltaTime;
            if(holdContact<.065f) return;
            string action=ActionNames[(int)StitchStep];
            if(!intake.Record(StepId,PositionName+" "+action+" "+needle.id,
                !Deep && StitchStep==StitchAction.Draw?"完成":"示教点")) return;
            if(StitchStep==StitchAction.Tighten) TieOff();
            PulseHaptic(hand.left);
            NextAction(StitchStep+1);
        }

        static readonly string[] ActionNames={"核对针线","夹针","入点","路径中点","对侧出点","带线","拉线","绕结 1","绕结 2","绕结 3","收结","回收针具","换剪刀","剪线","本针复核"};
        void ShowStitch()
        {
            if(StitchBlocked)
            {
                intake.Content(PositionName+"    暂停",stitchError+"\n已完成的其他针位保留。",
                    "放下器械，请护士帮助核对或更换。","请护士协助");
                return;
            }
            string title=PositionName+"    "+ActionNames[(int)StitchStep];
            string caption=MaterialCode+"    已完成表层 "+SkinDone+" / 3";
            if(StitchStep==StitchAction.Verify)
            {
                intake.Content(title,caption+"\n持针器    "+ledger[4].id+"\n本次领取一枚教学针，台面蓝点为夹持端。","握持键拿器械，扳机夹放。","核对并领针");
                return;
            }
            string body,button="检查进度";
            switch(StitchStep)
            {
                case StitchAction.Pick:body="握住持针器，将蓝点对准台面金环后扣住扳机。";break;
                case StitchAction.Recycle:body="保持扳机，将夹持端移入右侧回收口。\n入口变绿后只松开扳机。";break;
                case StitchAction.Park:body="教学针已回收。把持针器放回床旁台并松手。";button="换剪刀";break;
                case StitchAction.Cut:body="握住剪刀，让金色线尾进入两刃。\n线尾变绿后扣扳机，勿剪连接线。";break;
                case StitchAction.Done:body="已剪线，请将剪刀放回床旁台。\n"+caption;button="复核本针";break;
                default:body="保持夹针，移动绿色针尖到金环。\n按顺序经过提示点，稍停后再移动。";break;
            }
            intake.Content(title,body,"示教针    "+needle.id,button);
        }
    }
}
