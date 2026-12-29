using System;
using System.Collections.Generic;
using Autohand;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace ShuQi.VR
{
    // 将交互附在已保存场景的真实台面上。位置均从台面近边中心起算，单位为米。
    internal sealed class PreparationBench
    {
        public static readonly Color Mint=new Color(.10f,.83f,.70f), Gold=new Color(1f,.66f,.16f),
            Red=new Color(.96f,.28f,.18f), Blue=new Color(.14f,.61f,.98f), Navy=new Color(.045f,.14f,.20f);
        public readonly Transform root;
        public readonly Vector3 edge;
        public readonly Bounds surface;
        public readonly Transform stand;
        readonly Material material;
        readonly Font font;

        public PreparationBench(Transform area,ProcedureIntake ui,Material mat,Transform station=null)
        {
            var table=area.Find("SM_OPR_Table_02/IntakeTableSurface").GetComponent<BoxCollider>();
            surface=table.bounds;
            edge=new Vector3(surface.center.x,surface.max.y+.012f,surface.min.z);
            root=new GameObject("PreparationInteraction").transform;
            root.SetParent(area,false);
            root.position=edge;
            material=mat;
            font=ui.heading.font;
            stand=station;
            if(!stand)
            {
                stand=new GameObject("Spawn_InitialCount").transform;
                stand.SetParent(root,false);
                stand.position=new Vector3(edge.x,ui.bedsideStand.position.y,edge.z-.26f);
            }
        }

        public static void Tint(Renderer r,Color color)
        {
            var props=new MaterialPropertyBlock();
            r.GetPropertyBlock(props);
            props.SetColor("_BaseColor",color);
            props.SetColor("_Color",color);
            r.SetPropertyBlock(props);
        }

        public GameObject Shape(string name,Vector3 at,Vector3 size,Color color,PrimitiveType type=PrimitiveType.Cube)
        {
            var go=GameObject.CreatePrimitive(type);
            go.name=name;
            go.layer=LayerMask.NameToLayer("Ignore Raycast");
            go.transform.SetParent(root,false);
            go.transform.localPosition=at;
            go.transform.localScale=size;
            var col=go.GetComponent<Collider>();
            // AutoHand collects non-trigger colliders before deferred destruction runs.
            col.isTrigger=true;
            col.enabled=false;
            Object.Destroy(col);
            var r=go.GetComponent<Renderer>();
            r.sharedMaterial=material;
            Tint(r,color);
            return go;
        }

        public Text Label(Transform owner,string value,float width,Vector3 offset,float tilt=56)
        {
            var rect=new GameObject("Label",typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(root,false);
            rect.position=owner.position+offset;
            rect.localRotation=Quaternion.Euler(tilt,0,0);
            rect.sizeDelta=new Vector2(300,92);
            rect.localScale=Vector3.one*(width/300f);
            rect.SetParent(owner,true);
            rect.gameObject.layer=5;
            rect.gameObject.AddComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var text=new GameObject("Text",typeof(RectTransform)).AddComponent<Text>();
            text.transform.SetParent(rect,false);
            text.rectTransform.sizeDelta=rect.sizeDelta;
            text.font=font;
            text.fontSize=55;
            text.alignment=TextAnchor.MiddleCenter;
            text.raycastTarget=false;
            text.text=value;
            return text;
        }

        public static Grabbable Grab(GameObject go,Vector3 size)
        {
            int layer=LayerMask.NameToLayer("Grabbable");
            foreach(var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=layer;
            var box=go.AddComponent<BoxCollider>();
            box.size=size;
            var body=go.AddComponent<Rigidbody>();
            body.mass=.08f;
            body.interpolation=RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            var grab=go.AddComponent<Grabbable>();
            grab.body=body;
            grab.singleHandOnly=true;
            grab.allowHeldSwapping=true;
            grab.throwPower=.15f;
            grab.heldIgnoreColliders??=new List<Collider>();
            return grab;
        }

        public static void Put(Grabbable g,Vector3 position,Quaternion rotation,bool locked=false)
        {
            var rb=g.body;
            if(!rb.isKinematic) rb.velocity=rb.angularVelocity=Vector3.zero;
            rb.useGravity=!locked;
            if(locked) rb.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            rb.isKinematic=locked;
            if(!locked) rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            g.isGrabbable=!locked;
            g.transform.SetPositionAndRotation(position,rotation);
            rb.position=position;
            rb.rotation=rotation;
        }

        // 只复用模型与材质。原非凸碰撞、旧脚本、桌面固定缩放不带入动态根节点。
        public Grabbable Item(Transform model,string id,Vector3 home)
        {
            var go=new GameObject(id);
            go.transform.SetParent(root,false);
            go.transform.position=home;
            var visual=new GameObject("Model").transform;
            visual.SetParent(go.transform,false);
            var parts=model.GetComponentsInChildren<MeshFilter>(true);
            var bounds=new Bounds();
            bool first=true;
            foreach(var part in parts)
            {
                var source=part.GetComponent<MeshRenderer>();
                if(!part.sharedMesh || !source) continue;
                var mesh=new GameObject(part.name);
                mesh.transform.SetParent(visual,false);
                mesh.transform.localPosition=part.transform.position-model.position;
                mesh.transform.localRotation=part.transform.rotation;
                mesh.transform.localScale=part.transform.lossyScale;
                mesh.AddComponent<MeshFilter>().sharedMesh=part.sharedMesh;
                var r=mesh.AddComponent<MeshRenderer>();
                r.sharedMaterials=source.sharedMaterials;
                if(first) bounds=r.bounds;
                else bounds.Encapsulate(r.bounds);
                first=false;
            }
            if(first) throw new InvalidOperationException("清点物品缺少网格 "+model.name);
            visual.position+=home-bounds.center;
            // 统一到清点卡的显示尺寸，后续正式操作取原比例模型。
            var size=bounds.size;
            if(size.z>size.x)
            {
                visual.RotateAround(home,Vector3.up,90);
                size=new Vector3(size.z,size.y,size.x);
            }
            float scale=Mathf.Min(.128f/Mathf.Max(.001f,size.x),.034f/Mathf.Max(.001f,size.y),.073f/Mathf.Max(.001f,size.z));
            visual.position=home+(visual.position-home)*scale;
            visual.localScale=Vector3.one*scale;
            return Grab(go,Vector3.Max(size*scale,new Vector3(.075f,.023f,.036f)));
        }
    }
}
