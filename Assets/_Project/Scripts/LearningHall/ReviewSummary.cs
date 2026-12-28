using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using static ShuQi.VR.ProcedureCheckpoint;

namespace ShuQi.VR
{
    public sealed partial class LearningHallController
    {
        static readonly string[] Categories={"核查","无菌","器械","组织操作","沟通"};
        // 每一步只归入一类，避免同一事件被重复统计。异常与操作错误分列。
        internal static int Category(int n)
        {
            switch(n)
            {
                case 13:case 14:case 15:case 16:case 18:case 19:case 20:case 21:case 48:case 49:case 52:return 1;
                case 11:case 17:case 27:case 39:case 40:case 42:case 45:case 47:case 51:return 2;
                case 9:case 10:case 23:case 28:case 29:case 30:case 31:case 32:case 33:case 34:case 35:
                case 37:case 38:case 41:case 43:case 44:case 46:case 53:return 3;
                case 7:case 8:case 25:case 54:case 55:case 56:case 58:return 4;
                default:return 0;
            }
        }
        readonly Text[,] totals=new Text[5,7];
        Text summaryHeader,summaryFooter,saveState;
        Button confirmSave,summaryHome,summaryQuit;

        void BuildSummary(Transform panel)
        {
            summaryHeader=Label(panel,"SummaryTitle",0,321,2010,85,37);
            string[] names={"环节","已完成","错误","异常","纠正","求助","用时"};
            int[] columns={-834,-500,-225,12,246,482,801};
            for(int row=-1;row<5;row++)
            {
                int y=218-(row+1)*75;
                if(row>=0 && row%2==0)
                {
                    var stripe=Box(panel,"Row",0,y,1970,70).gameObject.AddComponent<Image>();
                    stripe.raycastTarget=false;
                    stripe.color=new Color(.09f,.25f,.31f,.65f);
                }
                for(int i=0;i<7;i++)
                {
                    var cell=Label(panel,"Cell"+row+"-"+i,columns[i],y,i==0||i==6?309:221,70,39,row<0?names[i]:"");
                    if(row<0 || i==0) cell.color=LightBlue;
                    if(row>=0) totals[row,i]=cell;
                }
            }
            summaryFooter=Label(panel,"ScopeAndTime",0,-236,2030,79,33);
            saveState=Label(panel,"SaveStatus",0,-327,2010,80,37);
            confirmSave=ActionButton(panel,"ConfirmSave","确认本地保存",-676,-442,611,ConfirmLocal,96);
            summaryHome=ActionButton(panel,"SummaryHome","返回主页",0,-442,611,()=>{ if(summaryHome.interactable) ShowHome(); },96);
            summaryQuit=ActionButton(panel,"SummaryQuit","保存并退出",676,-442,611,()=>{
                if(!summaryQuit.interactable) return;
                rig.Pause(); rig.SaveAndQuit();
            },96);
            confirmSave.image.color=Selected;
        }

        static bool StepDone(TrainingRecord r,int n)
        {
            var step=Code(n);
            if(n==59) return r.events.Exists(e=>e.step==step && e.kind=="结束");
            if(n>=42 && n<=45)
            {
                for(int i=1;i<=3;i++)
                    if(!r.events.Exists(e=>e.step==step && e.kind=="完成" && e.message.StartsWith("表层 "+i+" "))) return false;
                return true;
            }
            return r.events.Exists(e=>e.step==step && e.kind=="完成");
        }

        void RenderSummary(TrainingRecord r)
        {
            summaryHeader.text=r.mode+Scope(r)+"    "+r.status+"    /    有效时长 "+r.elapsedSeconds.ToString("F1")+" 秒\n"+r.id;
            int batch=r.practiceBatch;
            int start=batch>0?Starts[batch]:5,end=batch>0?Starts[batch+1]:60;
            int skipped=0;
            for(int row=0;row<5;row++)
            {
                float seconds=0;
                int done=0,required=0;
                for(int n=start;n<end;n++)
                {
                    if(Category(n)!=row) continue;
                    if(r.stepSeconds?.Length==60) seconds+=r.stepSeconds[n];
                    if(n==41 && r.events.Exists(e=>e.step=="S41" && e.kind=="不适用")) { skipped++; continue; }
                    required++;
                    if(StepDone(r,n)) done++;
                }
                int Count(string kind)=>r.events.Count(e=>e.kind==kind && Number(e.step)>=start && Number(e.step)<end && Category(Number(e.step))==row);
                totals[row,0].text=Categories[row];
                totals[row,1].text=required==0?"—":done+" / "+required;
                totals[row,2].text=Count("错误").ToString();
                totals[row,3].text=(Count("异常")+Count("返工")).ToString();
                totals[row,4].text=Count("纠正").ToString();
                totals[row,5].text=Count("求助").ToString();
                totals[row,6].text=r.stepSeconds?.Length==60 && required>0?seconds.ToString("F1")+" 秒":"—";
            }
            summaryFooter.text=Code(start)+"–"+Code(end-1)+"    按步骤统计"+(skipped>0?"，S41 不适用已排除":"")+
                "    /    分类用时不含转场    /    仅回顾训练过程，不评定临床能力";
            saveState.color=LightBlue;
            saveState.text="请确认将记录保存到本机。";
            confirmSave.GetComponentInChildren<Text>().text="确认本地保存";
            summaryHome.interactable=summaryQuit.interactable=false;
        }

        void ConfirmLocal()
        {
            bool saved=HallRecords.SaveAll();
            summaryHome.interactable=summaryQuit.interactable=saved;
            confirmSave.GetComponentInChildren<Text>().text=saved?"再次保存":"重试保存";
            saveState.color=saved?LightBlue:GoldText;
            saveState.text=saved?"本地保存成功，已校验。可以返回主页或退出。":"保存失败，记录仍在内存中。"+Short(HallRecords.LastError??"",42);
        }
    }
}
