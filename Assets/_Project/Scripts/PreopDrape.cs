using System.Collections.Generic;
using UnityEngine;
using static ShuQi.VR.PreparationBench;

namespace ShuQi.VR
{
    public sealed partial class PreopCheck
    {
        LineRenderer drapeRing;
        Mesh drapeMesh;
        public Vector3 DrapeTarget=>operationSiteRoot.TransformPoint(0,.088f,0);

        void StartDrape()
        {
            CurrentStage=Stage.S21;
            foreach(var dot in wipeDots) dot.gameObject.SetActive(false);
            pool.gameObject.SetActive(false);
            if(!FoldedDrape)
            {
                var go=new GameObject("FoldedSterileDrape");
                go.transform.SetParent(fieldStand,false);
                go.transform.position=FieldTray+Vector3.up*.04f;
                Prop(go.transform,"Fold",go.transform.position,new Vector3(.144f,.035f,.115f),new Color(.04f,.49f,.52f));
                Prop(go.transform,"Up",go.transform.position+Vector3.up*.019f,new Vector3(.118f,.003f,.014f),Color.white);
                FoldedDrape=PreparationBench.Grab(go,new Vector3(.144f,.039f,.115f));
                drapeRing=new GameObject("DrapeAlignment").AddComponent<LineRenderer>();
                drapeRing.transform.SetParent(operationSiteRoot,false);
                drapeRing.useWorldSpace=false;
                drapeRing.sharedMaterial=prepMaterial;
                drapeRing.loop=true;
                drapeRing.widthMultiplier=.004f;
                drapeRing.positionCount=48;
                for(int i=0;i<48;i++)
                {
                    float a=i*Mathf.PI/24;
                    drapeRing.SetPosition(i,new Vector3(Mathf.Cos(a)*.08f,.033f,Mathf.Sin(a)*.085f));
                }
                Tint(drapeRing,Gold);
            }
            drapeRing.enabled=true;
            holdContact=0;
            ShowField();
        }

        void ReturnToDry()
        {
            if(!intake.Record("S21","X05 重新发现积液，撤回铺巾许可","异常")) return;
            drapeRing.enabled=false;
            if(ExpandedDrape) ExpandedDrape.gameObject.SetActive(false);
            if(DrapePlaced) drapeLost=true;
            DrapePlaced=false;
            foreach(var dot in wipeDots) dot.gameObject.SetActive(true);
            StartWait(Stage.S20);
        }

        void UpdateDrape()
        {
            if(Scenario.pooling && !HandsHoldingAnything()) { ReturnToDry(); return; }
            if(drapeLost || DrapePlaced) return;
            var cloth=FoldedDrape.transform;
            var p=operationSiteRoot.InverseTransformPoint(cloth.position);
            var hand=Holding(FoldedDrape);
            bool overSite=Mathf.Abs(p.x)<.055f && Mathf.Abs(p.z)<.061f;
            bool dirty=cloth.position.y<FieldTray.y-.07f || (p.y<.025f && Mathf.Abs(p.x)<.18f && Mathf.Abs(p.z)<.18f);
            if(!hand && !FoldedDrape.beingGrabbed && !OnTray(FoldedDrape) && cloth.position.y<FieldTray.y+.11f) dirty=true;
            if(dirty)
            {
                if(!intake.Record("S21","X04 折巾掉落或越界，隔离原件。示教区坐标 "+p,"异常")) return;
                drapeLost=true;
                FoldedDrape.ForceHandsRelease();
                FoldedDrape.gameObject.SetActive(false);
                holdContact=0;
                ShowField();
                return;
            }
            bool aligned=hand && !Scenario.pooling && overSite && p.y>=.04f && p.y<.152f
                && Vector3.Dot(cloth.up,operationSiteRoot.up)>.48f;
            if(drapeAligned!=aligned)
            {
                drapeAligned=aligned;
                Tint(drapeRing,aligned?Mint:Gold);
            }
            if(!aligned)
            {
                holdContact=0;
                if(hand && overSite) intake.Notice(p.y>.15f?"向下靠近金色圆环。":"请保持白条朝上，勿穿过体表。");
                return;
            }
            holdContact+=Time.deltaTime;
            if(holdContact<.18f) return;
            if(!intake.Record("S21","折巾方向和窗口对齐，展开无菌巾")) return;
            DrapePlaced=true;
            drapeRing.enabled=false;
            PulseHaptic(hand.left);
            FoldedDrape.ForceHandsRelease();
            FoldedDrape.gameObject.SetActive(false);
            ExpandDrape();
            ShowField();
        }

        // 在患者坐标系采样现有人体表面，中间留出真实开口，避免覆盖 S09 笔迹。
        void ExpandDrape()
        {
            if(ExpandedDrape) { ExpandedDrape.gameObject.SetActive(true); return; }
            var body=patientReferenceRoot.GetComponentInChildren<MeshCollider>();
            ExpandedDrape=new GameObject("SterileWindow").transform;
            ExpandedDrape.SetParent(operationSiteRoot,false);
            const int n=24;
            var points=new Vector3[(n+1)*(n+1)];
            var triangles=new List<int>();
            for(int z=0;z<=n;z++) for(int x=0;x<=n;x++)
            {
                int i=z*(n+1)+x;
                var p=new Vector3((x-12)*.014f,.014f,(z-12)*.015f);
                var ray=new Ray(operationSiteRoot.TransformPoint(p+Vector3.up*.35f),-operationSiteRoot.up);
                if(body && body.Raycast(ray,out var hit,.65f))
                {
                    float y=operationSiteRoot.InverseTransformPoint(hit.point).y+.014f;
                    p.y=Mathf.Max(y,Mathf.Abs(p.x)<.104f && Mathf.Abs(p.z)<.115f?.014f:-.065f);
                }
                points[i]=p;
                if(x==n || z==n || (x>=7 && x<17 && z>=7 && z<17)) continue;
                triangles.Add(i); triangles.Add(i+n+1); triangles.Add(i+1);
                triangles.Add(i+1); triangles.Add(i+n+1); triangles.Add(i+n+2);
            }
            drapeMesh=new Mesh { name="TrainingDrape", vertices=points, triangles=triangles.ToArray() };
            drapeMesh.RecalculateNormals();
            ExpandedDrape.gameObject.AddComponent<MeshFilter>().sharedMesh=drapeMesh;
            var fabric=ExpandedDrape.gameObject.AddComponent<MeshRenderer>();
            fabric.sharedMaterial=lowerBodyCoverExpanded.GetComponent<Renderer>().sharedMaterial;
            Tint(fabric,new Color(.05f,.46f,.51f));
        }

        void OnDestroy()
        {
            if(drapeMesh) Destroy(drapeMesh);
        }
    }
}
