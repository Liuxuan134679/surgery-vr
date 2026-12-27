using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ShuQi.VR
{
    [DisallowMultipleComponent]
    public sealed class FollowupVisit : MonoBehaviour
    {
        [Header("S59 复诊日 · 模拟教学资料 · 可选异常复测")]
        public bool reportMismatch, abnormalReport, abnormalWound;
        [Tooltip("与上述异常一起使用。打开时求助仍不能解决，关闭后可再次求助。")]
        public bool unresolved;

        enum Page { Unavailable, Retry, Intro, Report, Result, Transfer, Inspect, Plan, Finish, Help, Return }
        Page page;
        TrainingSession session;
        FollowupData data;
        HallRigUI rig;
        Transform board,canvas,desk,back,marker;
        Text title,body,note,report;
        readonly Button[] cards=new Button[3];
        readonly Text[] labels=new Text[3];
        Button patch;
        bool moving,observed,asked,atBack;
        string fault;
        Color regular;

        bool Busy=>moving || HallRigUI.GameplayPaused || rig.TrackingSuspended || rig.ManualPause ||
            rig.Transitioning || (session && session.IsLoading);
        bool Valid=>session && session==TrainingSession.Current && session.AtFollowup &&
            session.Visit==data && session.VisitMatches;
        internal bool Ready=>page==Page.Finish && !Busy && Valid && observed && asked && atBack &&
            !reportMismatch && !abnormalReport && !abnormalWound && fault==null;
        string Stamp=>data.specimenId.Substring(0,11);
        string Finding=>abnormalReport?"结果待指导复核":"与本例脂肪瘤教学设定一致";

        void Awake()
        {
            rig=FindObjectOfType<HallRigUI>();
            desk=transform.Find("D_PlayerStandpoints/Spawn_Followup");
            back=transform.Find("D_PlayerStandpoints/Spawn_BackReview");
            board=transform.Find("FollowupBriefingPanel_LayoutPlaceholder");
            canvas=board.Find("FollowupCanvas");
            title=canvas.Find("Title").GetComponent<Text>();
            title.fontSize=69;
            body=canvas.Find("Context").GetComponent<Text>();
            body.rectTransform.anchoredPosition=new Vector2(0,78);
            note=canvas.Find("Footer").GetComponent<Text>();
            regular=note.color;
            canvas.Find("SceneCode").GetComponent<Text>().text="S59    /    时间跳转至复诊日    ·    模拟教学资料";
            EnableRay(canvas);
            canvas.Find("Background").GetComponent<Image>().raycastTarget=true;
            for(int i=0;i<cards.Length;i++)
            {
                int index=i;
                var image=canvas.Find("ActionCard_"+i).GetComponent<Image>();
                cards[i]=Bind(image);
                cards[i].onClick.AddListener(()=>Choose(index));
                labels[i]=canvas.Find("ActionLabel_"+i).GetComponent<Text>();
                labels[i].fontSize=50;
            }
            report=transform.Find("A_ConsultationDesk_ReportArea/SimulatedPathologyReport/ReportFields").GetComponent<Text>();
            var area=transform.Find("B_BackExaminationArea");
            marker=area.Find("Patient_PrimitivePlaceholder/UpperBody_LeanForward/WoundReviewMarker");
            var hint=area.Find("CarePlanLabel");
            hint.SetPositionAndRotation(marker.position-marker.forward*.03f-marker.up*.117f,marker.rotation);
            hint.localScale=Vector3.one*.00036f;
            EnableRay(hint);
            var imageBack=hint.gameObject.AddComponent<Image>();
            imageBack.color=new Color(.035f,.32f,.35f);
            var text=hint.Find("ExaminationLabel").GetComponent<Text>();
            text.color=Color.white;
            text.text="查看背部标记";
            patch=Bind(imageBack);
            patch.onClick.AddListener(Observe);
            patch.gameObject.SetActive(false);
        }

        static void EnableRay(Transform root)
        {
            var ray=root.gameObject.AddComponent<GraphicRaycaster>();
            ray.blockingObjects=GraphicRaycaster.BlockingObjects.ThreeD;
            ray.blockingMask=~LayerMask.GetMask("Hand","HandPlayer","Grabbing","Ignore Raycast");
        }

        static Button Bind(Image image)
        {
            image.raycastTarget=true;
            var b=image.gameObject.AddComponent<Button>();
            b.targetGraphic=image;
            b.navigation=new Navigation{mode=Navigation.Mode.None};
            return b;
        }

        IEnumerator Start()
        {
            session=TrainingSession.Current;
            moving=true;
            rig.BeginTransition();
            rig.fade.alpha=1;
            yield return null;
            while(session && session.IsLoading) yield return null;
            data=session?session.Visit:null;
            Place(desk);
            if(!Valid) Show(Page.Unavailable);
            else Show(session.ConfirmArrival()?Page.Intro:Page.Retry);
            rig.EndTransition();
            moving=false;
        }

        void Place(Transform stand)
        {
            rig.teleporter.CancelTeleport();
            rig.player.SetPosition(stand.position,stand.rotation);
            board.localScale=Vector3.one*.7f;
            board.rotation=stand.rotation;
            board.position+=stand.TransformPoint(0,1.77f,1.48f)-canvas.position;
        }

        IEnumerator MoveToBack()
        {
            moving=true;
            rig.BeginTransition();
            while(rig.fade.alpha<.99f) yield return null;
            if(!rig.TrackingSuspended && Valid && Save("前往背部复查位","流程"))
            {
                Place(back);
                atBack=true;
                Show(Page.Inspect);
            }
            rig.EndTransition();
            while(rig.fade.alpha>.01f) yield return null;
            moving=false;
        }

        bool Save(string message,string kind)
        {
            if(session.TryStep("S59",message,kind)) return true;
            Warn("保存失败，请重试本项。");
            return false;
        }

        void Warn(string message)
        {
            note.color=new Color(1,.75f,.44f);
            note.text=message;
        }

        void Observe()
        {
            if(Busy || page!=Page.Inspect || !atBack || !Valid || observed) return;
            if(abnormalWound) { Block("背部示教标记异常"); return; }
            if(!Save("核对背部示教标记及敷料 "+data.dressing,"复查")) return;
            observed=true;
            Show(Page.Inspect);
        }

        void Block(string reason)
        {
            if(!Save(reason+"，暂停复诊结算","异常")) return;
            fault=reason;
            Show(Page.Help);
        }

        void SeekHelp()
        {
            if(unresolved)
            {
                if(Save(fault+"，已求助，尚未解决","求助")) Warn("仍待指导复核，无法结算。可返回大厅保留未完成记录。");
                return;
            }
            if(!Save(fault+"，求助后指导人员已复核，需重新核对","纠正")) return;
            bool wound=fault=="背部示教标记异常";
            if(wound) abnormalWound=false;
            else if(fault=="标本编号不一致") reportMismatch=false;
            else abnormalReport=false;
            observed=asked=false;
            fault=null;
            Show(wound?Page.Inspect:Page.Report);
        }

        void Choose(int index)
        {
            if(Busy || !cards[index].gameObject.activeSelf) return;
            if(page==Page.Unavailable || page==Page.Return || (page==Page.Help && index==1))
            { rig.ReturnToHall(); return; }
            if(!Valid) { Show(Page.Unavailable); return; }
            if(page==Page.Help) { SeekHelp(); return; }
            if(page>=Page.Report && (reportMismatch || abnormalReport))
            { Block(reportMismatch?"标本编号不一致":"模拟报告提示异常"); return; }
            if(page>=Page.Plan && abnormalWound) { Block("背部示教标记异常"); return; }
            switch(page)
            {
                case Page.Retry:
                    if(session.ConfirmArrival()) Show(Page.Intro);
                    break;
                case Page.Intro:
                    if(Save("查看模拟病理报告 "+data.specimenId,"查看")) Show(Page.Report);
                    break;
                case Page.Report:
                    if(index==1)
                    {
                        if(Save("请指导人员协助比对报告与送检单","求助")) Warn("已复核模拟资料，请核对姓名、部位与标本编号。");
                    }
                    else if(Save("模拟报告核对 "+data.patient+" "+data.site+" "+data.specimenId,"核对")) Show(Page.Result);
                    break;
                case Page.Result:
                    if(Save("向患者说明模拟报告结果 "+Finding,"反馈")) Show(atBack?Page.Inspect:Page.Transfer);
                    break;
                case Page.Transfer:
                    StartCoroutine(MoveToBack());
                    break;
                case Page.Inspect:
                    if(index==0)
                    {
                        if(asked) { Warn("已经询问过患者。"); return; }
                        if(!Save("已询问患者复诊感受，模拟患者未报告新不适","复查")) return;
                        asked=true;
                        Show(Page.Inspect);
                    }
                    else if(!observed || !asked) Warn(!observed?"请点选背部标记下方的按钮。":"还需询问患者感受。");
                    else Show(Page.Plan);
                    break;
                case Page.Plan:
                    if(Save("说明本轮 "+data.thread+" 与 "+data.dressing+" 的复查结果及后续随访安排","反馈")) Show(Page.Finish);
                    break;
                case Page.Finish:
                    if(!session.Complete()) { Warn("结算未保存，请核实本轮信息并重试。"); return; }
                    Show(Page.Return);
                    rig.ReturnToHall();
                    break;
            }
        }

        void Show(Page next)
        {
            page=next;
            note.color=regular;
            patch.gameObject.SetActive(next==Page.Inspect && !observed);
            if(data!=null && next!=Page.Unavailable)
                report.text=data.patient+"    "+data.site+"\n"+(reportMismatch?"编号待核对":Stamp)+"\n"+
                    (next==Page.Help?"等待指导复核":next<Page.Result?"等待核对":Finding);
            else report.text="仅供模拟教学\n未收到本轮资料";
            switch(next)
            {
                case Page.Unavailable:
                    Panel("未收到有效的离室交接","请从学习大厅开始并完成本轮 S58 离室交接。","当前仅供预览，不进行结算。","返回大厅");
                    break;
                case Page.Retry:
                    Panel("到达记录保存失败","资料保留，请重新保存后继续。","当前不能继续复诊。","重试保存");
                    break;
                case Page.Intro:
                    Panel("复诊与结果沟通",data.patient+"    "+data.site+"    "+session.Record.DisplayCase+"\n本轮送检    "+Stamp,"时间已跳转，报告和复查结果均为模拟资料。","查看报告");
                    break;
                case Page.Report:
                    Panel("核对模拟病理报告","送检    "+data.patient+"    "+data.site+"    "+Stamp+"\n报告    "+data.patient+"    "+data.site+"    "+(reportMismatch?"SP-编号异常":Stamp),
                        abnormalReport?"报告提示需要指导人员复核。":"请核对两栏信息。","信息一致","请求复核");
                    break;
                case Page.Result:
                    Panel("模拟报告结果",Finding+"\n请向模拟患者解释本次报告。","结果仅用于本轮教学。","说明结果");
                    break;
                case Page.Transfer:
                    Panel("前往背部复查区","已完成报告反馈。下一步查看上背部标记并询问患者。","换位时保持站立，待画面恢复。","换位复查");
                    break;
                case Page.Inspect:
                    Panel("上背部复查",observed?"已查背部标记    ·    模拟外观符合病例设定":"向下看，点选患者背部标记下方的「查看背部标记」。",
                        asked?"患者    「没有新的不适。」":"本轮敷料    "+data.dressing,asked?"已询问":"询问感受","核对完成");
                    break;
                case Page.Plan:
                    Panel("说明后续安排",data.thread+"    表层 "+data.skinCount+" 针"+(data.deep?"    含深层演示":"")+"    "+data.dressing+
                        "\n模拟患者将按本轮复诊安排继续随访，后续处理由指导人员评估。","本场景只做复查与沟通。","说明随访安排");
                    break;
                case Page.Finish:
                    Panel("本轮复诊已核对","模拟报告、背部复查和后续反馈均已记录。","保存成功后返回大厅复盘。","完成并返回");
                    break;
                case Page.Help:
                    Panel("暂停复诊",fault+"\n请向指导人员求助，核实后再次检查。","未解决不能结算。","请求指导","返回大厅");
                    break;
                case Page.Return:
                    Panel("本轮训练已完成","记录已经保存。若返回失败，请重试返回。","重试不重复结算。","返回大厅");
                    break;
            }
        }

        void Panel(string heading,string lines,string status,params string[] choices)
        {
            title.text=heading;
            body.text=lines;
            note.text=status;
            for(int i=0;i<cards.Length;i++)
            {
                bool visible=i<choices.Length;
                cards[i].gameObject.SetActive(visible);
                labels[i].gameObject.SetActive(visible);
                if(!visible) continue;
                labels[i].text=choices[i];
                var pos=new Vector2((i-(choices.Length-1)*.5f)*550,-155);
                labels[i].rectTransform.anchoredPosition=pos;
                ((RectTransform)cards[i].transform).anchoredPosition=pos;
            }
        }
    }
}
