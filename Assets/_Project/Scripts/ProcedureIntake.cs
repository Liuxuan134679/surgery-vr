using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ShuQi.VR
{
    public sealed class ProcedureIntake : MonoBehaviour
    {
        // Handoff: S06 is saved and PreopCheck now owns the shared panel (S07+).
        public enum Page { Chart, Plan, Goal, Ready, Ask, Band, Compare, Stop, Readback, Finished, Handoff }
        public Page Current { get; private set; }
        public int Field { get; private set; }
        public bool Moving { get; private set; }

        [Header("模拟病例与腕带（仅供教学）")]
        public bool assessmentComplete=true;
        public string patientName="林安", birthDate="1988-06-12";
        public string bandName="林安", bandBirthDate="1988-06-12";
        public string plannedProcedure="浅表脂肪瘤切除术", plannedSite="上背部";
        public string statedProcedure="浅表脂肪瘤切除术", statedSite="上背部";
        [Header("T04 手套 · 与 Classic Hand 共用骨骼")]
        public Mesh gloveMesh;
        public Material gloveMaterial;
        [Header("S19–S26 教学配置 · 待医学审核")]
        public Mesh forcepsTrainingMesh;
        public FieldScenario field=new FieldScenario();
        [Header("S27–S38 单手示教 · 待医学审核")]
        public GameObject excisionStages;
        public Mesh contactRing;
        public ExcisionScenario excision=new ExcisionScenario();
        [Header("S39–S47 单手关闭示教 · 待医学审核")]
        public Mesh scissorsTrainingMesh;
        public ClosureScenario closure=new ClosureScenario();
        [Header("S48–S58 术后交接 · 待医学审核")]
        public PostopScenario postop=new PostopScenario();
        public Transform hygieneStand,exitStand;
        [Header("手柄、站位与角色")]
        public HallRigUI rig;
        public Transform chartStand, bedsideStand, bedsidePanel, nurseHead, band;
        public Canvas panel;
        public Button wristButton;
        public GameObject diagram;
        public Text stageLabel, caseLabel, heading, description, note, progress;
        public Button[] actions;
        public Image[] segments;

        static readonly string[] Fields={"姓名","出生日期","拟行手术","手术部位"};
        static readonly Color Mint=new Color(.34f,.96f,.81f), Warning=new Color(1,.74f,.42f),
            PrimaryButton=new Color32(6,128,128,255), SecondaryButton=new Color32(27,58,76,255);
        public PreopCheck preop;
        TrainingSession session;
        bool preview;
        public TrainingSession Session => session;
        public bool Preview => preview;
        Quaternion nurseRest;
        Coroutine gesture;
        public bool Guided => preview || session.Record.mode=="引导学习";
        bool AtBed => Current>=Page.Ask;
        string Step => AtBed?"S06":"S05";
        PreopCheck.Stage recordedStage;
        string recordedStep;
        internal string RecordingStep
        {
            get
            {
                if(!preop.Active) return Step;
                if(preop.CurrentStage==PreopCheck.Stage.Gloves) return preop.IsGloved(0) || preop.IsGloved(1)?"S16":"S15";
                if(recordedStage!=preop.CurrentStage)
                {
                    recordedStage=preop.CurrentStage;
                    recordedStep=recordedStage.ToString();
                }
                return recordedStep;
            }
        }
        public bool Busy => Moving || HallRigUI.GameplayPaused || rig.ManualPause || rig.Transitioning ||
                     rig.TrackingSuspended || (!preview && (!session || session.IsLoading));
        string ChartValue => Field==0?patientName:Field==1?birthDate:Field==2?plannedProcedure:plannedSite;
        string OtherValue => Field==0?bandName:Field==1?bandBirthDate:Field==2?statedProcedure:statedSite;
        bool Match => !string.IsNullOrWhiteSpace(ChartValue) && ChartValue==OtherValue;
        bool Eligible => assessmentComplete && !string.IsNullOrWhiteSpace(patientName) &&
            !string.IsNullOrWhiteSpace(birthDate) && plannedSite=="上背部" && plannedProcedure=="浅表脂肪瘤切除术";

        void Awake()
        {
            if(nurseHead) nurseRest=nurseHead.localRotation;
            if(!preop) preop=GetComponent<PreopCheck>();
            if(!preop) preop=gameObject.AddComponent<PreopCheck>();
            preop.intake=this;
            EnsureActions(Mathf.Max(4,preop.cards!=null?preop.cards.Length+1:4));
            wristButton.onClick.AddListener(()=>{ if(Current==Page.Band) Choose(0); });
            for(int i=0;i<actions.Length;i++) BindAction(i);
        }

        void BindAction(int index)
        {
            actions[index].onClick.RemoveAllListeners();
            actions[index].onClick.AddListener(()=>Choose(index));
        }

        public void EnsureActions(int count)
        {
            if(actions==null || actions.Length==0 || actions.Length>=count) return;
            int old=actions.Length;
            var template=actions[old-1];
            System.Array.Resize(ref actions,count);
            for(int i=old;i<count;i++)
            {
                var clone=Instantiate(template.gameObject,template.transform.parent);
                clone.name="Action"+i;
                var b=clone.GetComponent<Button>();
                b.onClick=new Button.ButtonClickedEvent();
                actions[i]=b;
                if(Application.isPlaying) BindAction(i);
            }
        }

        void Choose(int option)
        {
            if(Busy || !actions[option].gameObject.activeInHierarchy) return;
            // One click has exactly one handler: after the handoff every press goes to PreopCheck.
            if(Current==Page.Handoff) { preop.Choose(option); return; }
            switch(Current)
            {
                case Page.Chart:
                    if(!Eligible) { if(Record("X01 评估不全或病例超范围，暂停并请求指导","异常")) Notice("请由指导人员核实病例，当前不能进入手术。",true); return; }
                    if(Record("查看病历与部位示意")) Show(Page.Plan);
                    break;
                case Page.Plan:
                    if(option==1) Show(Page.Chart);
                    else if(Record("查阅预定方案")) Show(Page.Goal);
                    break;
                case Page.Goal:
                    if(option==2) { Show(Page.Plan); return; }
                    if(!Eligible) { Show(Page.Chart); return; }
                    if(option!=0)
                    {
                        if(Record("所选目标与手术计划不符","错误")) Notice("目标与计划不符，请重新查阅计划。",true);
                        return;
                    }
                    if(Record("已核实计划与目标 · "+plannedSite+" / "+plannedProcedure,"完成")) Show(Page.Ready);
                    break;
                case Page.Ready:
                    if(!Eligible) { Show(Page.Chart); return; }
                    if(HandsBusy()) { Notice("请先放下手中物品。",true); return; }
                    StartCoroutine(GoToBed());
                    break;
                case Page.Ask:
                    if(option!=0)
                    {
                        if(Record("未由患者主动说明两项身份信息","提示")) Notice("请听取患者自己的回答，再核实姓名和生日。",true);
                    }
                    else if(Record("已询问患者身份与拟行项目")) Show(Page.Band);
                    break;
                case Page.Band:
                    if(Record("读取腕带并与患者陈述比对")) { Field=0; Show(Page.Compare); }
                    break;
                case Page.Compare:
                    if(!Match) { Block(); return; }
                    if(option!=0)
                    {
                        if(Record(Fields[Field]+"申请复核","求助")) { Nurse(); Notice("护士    「已复查，请再比对这一项。」"); }
                        return;
                    }
                    if(!Record(Fields[Field]+"已核对")) return;
                    if(Field==3) Show(Page.Readback);
                    else { Field++; Show(Page.Compare); }
                    break;
                case Page.Stop:
                    if(!Record("X01 团队已复核"+Fields[Field]+"，重新核对全部项目","纠正")) return;
                    // Only the simulated team replaces a conflicting source. The chart never changes.
                    if(Field==0) bandName=patientName;
                    else if(Field==1) bandBirthDate=birthDate;
                    else if(Field==2) statedProcedure=plannedProcedure;
                    else statedSite=plannedSite;
                    Nurse(); Show(Page.Ask); Notice("护士    「已按模拟病例重新核实，请从问询开始复核。」");
                    break;
                case Page.Readback:
                    if(option==1) { Show(Page.Ask); return; }
                    if(!Eligible) { Notice("病例资料已失效。请暂停并请求指导。",true); return; }
                    int conflict=bandName!=patientName?0:bandBirthDate!=birthDate?1:statedProcedure!=plannedProcedure?2:statedSite!=plannedSite?3:-1;
                    if(conflict>=0) { Field=conflict; Block(); return; }
                    if(Record("身份两项、拟行手术与部位已读回，护士已确认","完成")) { Nurse(); Show(Page.Finished); }
                    break;
                case Page.Finished:
                    if(option==1) { rig.ReturnToHall(); return; }
                    // Continue only once the S07 entry event is on disk; otherwise stay on the S06 result.
                    if(preop.Begin()) Current=Page.Handoff;
                    break;
            }
        }

        void Block()
        {
            if(Record("X01 "+Fields[Field]+"冲突 · 病历 "+ChartValue+" / 核对来源 "+OtherValue,"异常")) Show(Page.Stop);
        }
        bool HandsBusy()
        {
            var p=rig.player;
            return p.handLeft.holdingObj || p.handRight.holdingObj || p.handLeft.IsGrabbing() || p.handRight.IsGrabbing();
        }

        public IEnumerator MoveTo(Transform stand,Vector3 panelPosition,Quaternion panelRotation,System.Action arrived)
        {
            Moving=true;
            yield return null;
            if(rig.ManualPause || rig.TrackingSuspended || HandsBusy()) { Moving=false; yield break; }
            rig.BeginTransition();
            while(rig.fade.alpha<.99f) yield return null;
            if(!rig.TrackingSuspended && !HandsBusy())
            {
                rig.teleporter.CancelTeleport();
                rig.player.SetPosition(stand.position,stand.rotation);
                panel.transform.SetPositionAndRotation(panelPosition,panelRotation);
                arrived();
            }
            rig.EndTransition();
            while(rig.fade.alpha>.01f) yield return null;
            Moving=false;
        }

        IEnumerator GoToBed() => MoveTo(bedsideStand,bedsidePanel.position,bedsidePanel.rotation,()=>Show(Page.Ask));

        public void Nurse()
        {
            if(!nurseHead) return;
            if(gesture!=null) StopCoroutine(gesture);
            gesture=StartCoroutine(NodMotion());
        }
        IEnumerator NodMotion()
        {
            float time=0;
            while(nurseHead && time<.75f)
            {
                if(!HallRigUI.GameplayPaused) time+=Time.deltaTime;
                nurseHead.localRotation=nurseRest*Quaternion.Euler(Mathf.Sin(time/.75f*Mathf.PI)*20,0,0);
                yield return null;
            }
            if(nurseHead) nurseHead.localRotation=nurseRest;
            gesture=null;
        }

        IEnumerator Start()
        {
            session=TrainingSession.Current;
            preview=!session;
            Moving=true;
            rig.BeginTransition();
            rig.fade.alpha=1;
            yield return null;
            while(!preview && session.IsLoading) yield return null;
            rig.teleporter.CancelTeleport();
            var point=preview?null:session.StartPoint;
            try
            {
                if(point!=null && point.batch>1)
                {
                    Current=Page.Handoff;
                    preop.Restore(point);
                }
                else
                {
                    if(point!=null)
                    {
                        patientName=point.patient;
                        birthDate=point.birth;
                        bandName=point.bandName;
                        bandBirthDate=point.bandBirth;
                        statedProcedure=point.statedProcedure;
                        statedSite=point.statedSite;
                        assessmentComplete=point.assessed;
                    }
                    Show(Page.Chart);
                    rig.player.SetPosition(chartStand.position,chartStand.rotation);
                    preop.Checkpoint(1);
                }
            }
            catch(System.Exception error) when(point!=null)
            {
                Debug.LogWarning("未能恢复批次 "+point.batch+" "+error);
                session.AddEvent("S61","阶段起点复核未通过，操作未开放。请从原病例重试。","中断");
                session.ReturnToHall();
                yield break;
            }
            rig.EndTransition();
            if(point!=null) while(rig.fade.alpha>.01f) yield return null;
            Moving=false;
        }

        bool Record(string message,string kind="操作") => Record(Step,message,kind);

        // Shared by PreopCheck with an explicit step number.
        public bool Record(string step,string message,string kind="操作")
        {
            if(preview || session.TryStep(step,message,kind)) return true;
            Notice("保存失败，当前进度已保留。请重试刚才的操作。",true);
            return false;
        }


        public void Notice(string message,bool alert=false)
        {
            note.color=alert?Warning:Mint;
            note.text=message;
        }

        void Show(Page page)
        {
            Current=page;
            int index=AtBed? (page==Page.Ask?0:page==Page.Band?1:page==Page.Readback?6:page==Page.Finished?7:2+Field) : (int)page;
            Layout(AtBed?"S06    床旁核对":"S05    术前病历",index,AtBed?8:4,AtBed);
            wristButton.transform.parent.gameObject.SetActive(page==Page.Band);
            ShowContent(page);
        }

        // Shared panel frame: stage title, case label, progress bar and text width.
        public void Layout(string stage,int index,int count,bool wide)
        {
            stageLabel.text=stage;
            caseLabel.text=(preview?TrainingRecord.CaseLabel+"    /    预览 · 不记录":session.Record.DisplayCase+"    /    "+session.Record.mode);
            diagram.SetActive(!wide);
            wristButton.transform.parent.gameObject.SetActive(false);
            count=Mathf.Clamp(count,1,segments.Length);
            progress.text=(index+1).ToString("00")+"  /  "+count.ToString("00");
            for(int i=0;i<segments.Length;i++)
            {
                var seg=segments[i];
                seg.gameObject.SetActive(i<count);
                seg.rectTransform.sizeDelta=new Vector2(336f/count-6,8);
                seg.rectTransform.anchoredPosition=new Vector2(-425+(i+.5f)*336f/count,226);
                seg.color=i<=index?Mint:new Color(.19f,.32f,.39f);
            }
            foreach(var t in new[]{heading,description})
            {
                t.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,wide?1144:811);
                var pos=t.rectTransform.anchoredPosition;
                t.rectTransform.anchoredPosition=new Vector2(wide?0:167,pos.y);
            }
        }

        void ShowContent(Page page)
        {
            switch(page)
            {
                case Page.Chart:
                    Content("病例摘要", "模拟患者    "+patientName+"        出生日期    "+birthDate+
                        "\n部位    "+plannedSite+"       单发  /  浅表\n术前评估    "+(Eligible?"已完成，符合本例训练范围":"资料待复核"),
                        Guided?"先核对患者资料与病灶位置，再查看预定方案。":"请阅读本例病历。","查看手术计划");
                    if(!Eligible) Notice("资料不完整或超出病例范围，请暂停并请求指导。",true);
                    break;
                case Page.Plan:
                    Content("手术计划", "拟行    "+plannedProcedure+"\n部位    "+plannedSite+"       麻醉    局部麻醉\n标本交接后，随访时核对病理结果。",
                        "本页为教学病例，病理结果待回报。","选择本例目标","返回病历");
                    break;
                case Page.Goal:
                    Content("本次的手术目标是？","请按病历中的拟行项目选择。\n可返回上一页重新查阅计划。",
                        "选择目标后，系统会检查是否与本例相符。","切除上背部肿物","仅换药","返回计划");
                    break;
                case Page.Ready:
                    Content("病历核对完成","已确认    "+plannedProcedure+"\n下一站    床旁核对患者身份、手术与部位。",
                        "请放下手中物品，保持站稳。画面将短暂淡出。","前往床旁");
                    break;
                case Page.Ask:
                    Content("请患者主动说明身份","患者已在床旁。请询问姓名和出生日期，\n再与病历、腕带核对。",Guided?"选择开放式问句，请患者自己回答。":"请选择问句。","请说出姓名和生日","您就是"+patientName+"吗？");
                    break;
                case Page.Band:
                    Content("患者回答","「我叫"+patientName+"，出生日期是 "+birthDate+"。」\n「这次是做"+statedSite+"的"+statedProcedure+"。」",
                        "指向患者手腕上的标签，也可从本页读取腕带。","读取患者腕带");
                    break;
                case Page.Compare:
                    Content("核对"+Fields[Field]+"    "+(Field+1)+" / 4",
                        "病历记录       "+ChartValue+"\n"+(Field<2?"腕带信息       ":"患者陈述       ")+OtherValue+
                        (Field<2?"\n患者回答       "+ChartValue:""),
                        "核对两侧信息。若发现差异，请暂停并请求复核。","信息一致","有差异，暂停");
                    break;
                case Page.Stop:
                    Content("暂停核对    /    "+Fields[Field]+"不符",
                        "病历记录       "+ChartValue+"\n"+(Field<2?"腕带信息       ":"患者陈述       ")+OtherValue+
                        "\n已暂停推进，请交由虚拟团队核实。",
                        "X01    不能自行修改病历或跳过此项。","请求团队复核");
                    note.color=Warning;
                    break;
                case Page.Readback:
                    Content("向护士读回核对结果",patientName+"     /     "+birthDate+"\n"+plannedSite+"     /     "+plannedProcedure,
                        "确认四项内容后，请护士复核。","读回并请护士确认","重新核对");
                    break;
                case Page.Finished:
                    Content("入场核对完成","护士    「身份、手术及部位已核实。」\n下一步    S07  病史、用药与过敏问询",
                        "可继续问询，或返回大厅查看本轮记录（病例仍未完成）。","继续 S07 问询","返回大厅复盘");
                    break;
            }
        }

        public void Content(string title,string body,string hint,params string[] labels)
        {
            if(labels.Length>actions.Length) EnsureActions(labels.Length);
            heading.text=title;
            description.text=body;
            Notice(hint);
            float w=1160f/labels.Length;
            for(int i=0;i<actions.Length;i++)
            {
                var b=actions[i]; b.gameObject.SetActive(i<labels.Length);
                if(i>=labels.Length) continue;
                var rect=(RectTransform)b.transform;
                rect.anchoredPosition=new Vector2(-580+w*(i+.5f),-271);
                rect.sizeDelta=new Vector2(w-16,108);
                b.GetComponentInChildren<Text>(true).text=labels[i];
            }
            Highlight(0);
        }

        public void Highlight(int primary)
        {
            for(int i=0;i<actions.Length;i++)
                if(actions[i] && actions[i].targetGraphic)
                    actions[i].targetGraphic.color=i==primary?PrimaryButton:SecondaryButton;
        }
    }
}
