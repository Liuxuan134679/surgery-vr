using Autohand;
using UnityEngine;
using UnityEngine.UI;

namespace ShuQi.VR
{
    public enum Drill { Basic, Assembly, Transfer, Cutting }

    [DefaultExecutionOrder(500)]
    public sealed class InstrumentDrills : MonoBehaviour
    {
        public LearningHallController hall;
        public Button[] tabs;
        public Text startLabel;
        public Transform cottonStation, cotton, cottonHome, targetDish;
        public Transform cutStation, cutMark, upperStrand, lowerStrand;
        public Renderer dishRing, cutBand;
        public Material readyMaterial, targetMaterial;
        public Drill Selected { get; private set; }
        public bool Running { get; private set; }
        public bool Carrying { get; private set; }
        public bool Lifted { get; private set; }
        public bool Cut { get; private set; }
        bool armed, falling;
        float speed, nextStart;
        string cue;
        ScalpelAssembly scalpel;
        const float BallRadius=.012f;
        const float DishRadius=.053f;
        static readonly string[] Titles={"基础练习","手术刀组装","镊子夹取","剪刀剪切"};
        static readonly string[] Instructions={
            "",
            "分别握住刀柄和刀片，将刀片移近刀柄前端。\n刀片吸附并锁定后，拿刀片的手会自动松开。",
            "用镊尖对准白色棉球，扣住扳机并提起。\n移到右侧圆盘上方，圆环变绿后松开扳机。",
            "将练习线的金色标记放在张开的两刃之间。\n标记变绿后扣动扳机，剪断练习线。"
        };
        public DrillRecord Record
        {
            get
            {
                var p=HallRecords.Progress;
                switch(Selected)
                {
                    case Drill.Assembly: return p.assembly;
                    case Drill.Transfer: return p.transfer;
                    case Drill.Cutting: return p.cutting;
                    default: return null;
                }
            }
        }

        void Start()
        {
            scalpel=hall.tools[0].GetComponent<ScalpelAssembly>();
            scalpel.socket.OnPlaceEvent+=OnAssembly;
            for(int i=0;i<tabs.Length;i++)
            {
                var kind=(Drill)i;
                tabs[i].onClick.AddListener(()=>hall.SelectDrill(kind));
            }
        }
        void OnDestroy()
        {
            if(scalpel && scalpel.socket) scalpel.socket.OnPlaceEvent-=OnAssembly;
        }
        void OnAssembly(PlacePoint point, Grabbable placed)
        {
            if(Running && Selected==Drill.Assembly && placed==scalpel.blade && scalpel.Assembled && !HallRigUI.GameplayPaused)
                Complete("刀片已锁定，手术刀组装完成。");
        }
        public void Select(Drill kind)
        {
            StopRound();
            Selected=kind;
            nextStart=0;
            RefreshTabs();
        }
        public void RefreshTabs()
        {
            var p=HallRecords.Progress;
            for(int i=0;i<tabs.Length;i++)
            {
                var data=i==1?p.assembly:i==2?p.transfer:i==3?p.cutting:null;
                int attempts=data==null?p.attempts:data.attempts;
                int done=data==null?p.completions:data.completions;
                tabs[i].image.color=i==(int)Selected ? new Color(.02f,.46f,.49f) : new Color(.11f,.23f,.28f);
                tabs[i].GetComponentInChildren<Text>(true).text=Titles[i]+"\n尝试 "+attempts+"   完成 "+done;
            }
            startLabel.text=Selected==Drill.Basic?"开始 / 重试":Running?"重试（新一轮）":Record.attempts>0?"再次练习":"开始专项";
        }
        public void StopRound()
        {
            Running=Carrying=Lifted=falling=Cut=armed=false;
            cottonStation.gameObject.SetActive(false);
            cutStation.gameObject.SetActive(false);
        }
        public void Begin()
        {
            if(Time.unscaledTime<nextStart) return;
            nextStart=Time.unscaledTime+.45f;
            foreach(var tool in hall.tools) tool.ResetTool();
            Record.attempts++;
            Record.lastCompleted=false;
            Running=true;
            cottonStation.gameObject.SetActive(Selected==Drill.Transfer);
            cutStation.gameObject.SetActive(Selected==Drill.Cutting);
            ResetTargets();
            RefreshTabs();
            Save("本轮已开始。复位器械不增加次数。");
        }
        public void ResetTargets()
        {
            if(!Running) { StopRound(); return; }
            armed=Carrying=Lifted=falling=Cut=false;
            cue=null;
            cotton.position=cottonHome.position;
            dishRing.sharedMaterial=targetMaterial;
            cutBand.sharedMaterial=targetMaterial;
            upperStrand.localRotation=lowerStrand.localRotation=Quaternion.identity;
            cutMark.gameObject.SetActive(true);
            Cue(Selected==Drill.Assembly?"拿起刀片，靠近刀柄的安装位。":
                Selected==Drill.Transfer?"张开镊子，靠近棉球。":"张开剪刀，对准金色标记。");
        }
        void Save(string message)
        {
            hall.SetNotice(HallRecords.SaveProgress()?message:HallRecords.LastError+"。请回主页重试保存。");
        }
        void Complete(string message)
        {
            if(!Running) return;
            Running=false;
            Record.completions++;
            Record.lastCompleted=true;
            RefreshTabs();
            Cue(message);
            Save(message);
        }
        void Cue(string message)
        {
            if(cue==message) return;
            cue=message;
            ShowInstructions();
        }
        public void ShowInstructions()
        {
            var record=Record;
            string state=Running?"练习中":record.attempts==0?"尚未开始":record.lastCompleted?"最近一轮已完成":"最近一轮未完成";
            hall.practiceStatus.text=Titles[(int)Selected]+"    /    "+state+"\n\n"+Instructions[(int)Selected]+"\n\n"+
                (Running?cue:record.lastCompleted?"练习已完成。可再次练习或切换项目。":"点击下方开始按钮记录一次尝试。自由操作不计次。");
        }
        // Both meshes point along local -X. Their centres and blade extents come from the LOD0 meshes.
        public Vector3 PinchPoint => hall.tools[1].jaws.transform.TransformPoint(-.104f,.00746f,-.00028f);
        internal static bool InBlades(Transform jaws,Vector3 position,Vector3 direction)
        {
            Vector3 mark=jaws.InverseTransformPoint(position);
            Vector3 wire=jaws.InverseTransformDirection(direction);
            float normal=Mathf.Abs(wire.y);
            if(normal<.35f) return false;
            float along=(.0014f-mark.y)/wire.y;
            if(Mathf.Abs(along)>.022f) return false;
            Vector3 cross=mark+wire*along;
            return cross.x>-.087f && cross.x<-.039f && Mathf.Abs(cross.z)<.003f+(-cross.x-.0236f)*.18f;
        }
        bool AboveDish()
        {
            var local=targetDish.InverseTransformPoint(cotton.position);
            return Lifted && local.y>=BallRadius && local.y<.23f && local.x*local.x+local.z*local.z<DishRadius*DishRadius;
        }
        void LateUpdate()
        {
            if(HallRigUI.GameplayPaused) return;
            if(Cut && lowerStrand.localRotation!=Quaternion.Euler(0,0,-74))
            {
                upperStrand.localRotation=Quaternion.RotateTowards(upperStrand.localRotation,Quaternion.Euler(0,0,-36),Time.deltaTime*180);
                lowerStrand.localRotation=Quaternion.RotateTowards(lowerStrand.localRotation,Quaternion.Euler(0,0,-74),Time.deltaTime*240);
            }
            if(!Running || Selected==Drill.Assembly) return;
            if(falling)
            {
                // A valid release falls vertically to the tray. The cotton cannot be grabbed by hand.
                speed+=9.81f*Time.deltaTime;
                Vector3 end=cotton.position;
                end.y=targetDish.position.y+BallRadius;
                cotton.position=Vector3.MoveTowards(cotton.position,end,speed*Time.deltaTime);
                if(cotton.position==end) { falling=false; Complete("棉球已放入目标盘。"); }
                return;
            }
            bool transfer=Selected==Drill.Transfer;
            var tool=hall.tools[transfer?1:2];
            var held=tool.Grab.GetHeldBy();
            if(held.Count==0)
            {
                if(armed) Cue(transfer?"请拿起镊子，对准棉球。":"请拿起剪刀，对准金色标记。");
                armed=false;
                if(Carrying) Miss("请保持握持器械，松开扳机放下棉球。");
                if(!transfer) cutBand.sharedMaterial=targetMaterial;
                return;
            }
            float squeeze=held[0].GetSqueezeAxis();
            if(Carrying)
            {
                cotton.position=PinchPoint;
                Lifted|=cotton.position.y>cottonHome.position.y+.035f;
                bool valid=AboveDish();
                dishRing.sharedMaterial=valid?readyMaterial:targetMaterial;
                Cue(valid?"已对准圆盘，松开扳机。":Lifted?"保持夹紧，移到右侧圆盘上方。":"棉球已夹住，向上提起。");
                if(squeeze<=.25f)
                {
                    if(valid) { Carrying=false; falling=true; speed=0; }
                    else Miss("未提起或未对准圆盘，棉球已回到原位。");
                }
                return;
            }
            if(squeeze<=.25f && tool.jaws.GetBlendShapeWeight(0)>55) armed=true;
            bool aligned=transfer ? (PinchPoint-cotton.position).sqrMagnitude<=.018f*.018f : InBlades(tool.jaws.transform,cutMark.position,cutMark.up);
            if(!transfer) cutBand.sharedMaterial=armed && aligned?readyMaterial:targetMaterial;
            if(armed && aligned) Cue(transfer?"镊尖已对准，扣住扳机。":"线已在两刃之间，扣动扳机。");
            else if(armed) Cue(transfer?"将张开的镊尖移到棉球上。":"让两刃夹住金色标记。");
            if(!armed || squeeze<.65f) return;
            armed=false;
            if(!aligned) { Cue("没有对准，请松开扳机后重试。"); return; }
            if(transfer)
            {
                Carrying=true;
                cotton.position=PinchPoint;
            }
            else
            {
                Cut=true;
                cutMark.gameObject.SetActive(false);
                Complete("练习线已剪断。");
            }
        }
        void Miss(string message)
        {
            Carrying=Lifted=armed=false;
            cotton.position=cottonHome.position;
            dishRing.sharedMaterial=targetMaterial;
            Cue(message);
        }
    }
}
