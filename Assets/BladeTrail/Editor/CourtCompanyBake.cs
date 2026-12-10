using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace BladeTrail.Editors
{
    public static class CourtCompanyBake
    {
        const string Base="Assets/BladeTrail/Boss/Gatekeeper/";
        const string Models=Base+"MeshyModels/";
        const string Output=Base+"Resources/IgrisCourt/Company.asset";
        static readonly string[] Tiles={"CS_Enamel","CS_Mantle","CS_Plume","CS_Visor","Sentinel_Enamel","GO_Gilding","CS_Eyes","White"};
        static T Load<T>(string path) where T:UnityEngine.Object => AssetDatabase.LoadAssetAtPath<T>(path);
        static GameObject Model(string name)=>Load<GameObject>(Models+name+".fbx");
        static AnimationClip Clip(GameObject model,string name)=>AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(model))
            .OfType<AnimationClip>().First(x=>x.name==name);

        [MenuItem("Tools/Blade Trail/Bake Throne Company")]
        public static void Bake()
        {
            var company=Load<CourtCompany>(Output);
            if(!company){company=ScriptableObject.CreateInstance<CourtCompany>();AssetDatabase.CreateAsset(company,Output);}
            company.crimson=Model("Crimson_Sentinel");company.iron=Model("Iron_Sentinel");company.oathblade=Model("Gilded_Oathblade");
            var atlas=Load<Texture2D>(Base+"LiveryAtlas.png");
            if(!atlas)throw new FileNotFoundException("Bake LiveryAtlas.png with Tools/Gatekeeper/livery.py");
            if(!company.livery){company.livery=new Material(Load<Shader>(Base+"CourtLivery.shader")){name="Moon and blood"};AssetDatabase.AddObjectToAsset(company.livery,company);}
            company.livery.mainTexture=atlas;
            company.crimsonMesh=AtlasMesh(company.crimson,company.crimsonMesh,company);
            company.ironMesh=AtlasMesh(company.iron,company.ironMesh,company);
            company.bladeMesh=AtlasMesh(company.oathblade,company.bladeMesh,company);
            company.crimsonClips=CourtCompany.Actions.Select(x=>Clip(company.crimson,x=="Hit"||x=="Death"?"Idle":x)).ToArray();
            Mesh Part(Mesh existing,string name){if(existing)return existing;var m=new Mesh{name=name};AssetDatabase.AddObjectToAsset(m,company);return m;}
            company.royalGlove=Part(company.royalGlove,"Crimson clenching gauntlet");CourtGauntletBake.Fill(company.royalGlove,true);
            company.watchGlove=Part(company.watchGlove,"Iron clenching gauntlet");CourtGauntletBake.Fill(company.watchGlove,false);
            company.halberd=Part(company.halberd,"Iron watch spear");WatchArms.Build(company.halberd,false);
            company.shield=Part(company.shield,"Fluted watch shield");WatchArms.Build(company.shield,true);
            company.effigy=Part(company.effigy,"Effigy of the first watch");
            var statue=UnityEngine.Object.Instantiate(company.iron);
            try {
                var renderer=statue.GetComponentInChildren<SkinnedMeshRenderer>();
                renderer.sharedMesh=company.ironMesh;
                var temp=new Mesh();renderer.BakeMesh(temp);
                company.effigy.indexFormat=temp.vertexCount*temp.subMeshCount>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
                company.effigy.CombineMeshes(Enumerable.Range(0,temp.subMeshCount).Select(s=>new CombineInstance{mesh=temp,subMeshIndex=s,transform=renderer.transform.localToWorldMatrix}).ToArray(),true,true);
                UnityEngine.Object.DestroyImmediate(temp);
                var vertices=company.effigy.vertices;var coords=new Vector2[vertices.Length];var colors=new Color[vertices.Length];
                for(int i=0;i<vertices.Length;i++){coords[i]=new Vector2(.875f,.25f);float shade=.35f+.08f*Mathf.Clamp01(vertices[i].y);colors[i]=new Color(shade,shade*1.04f,shade*1.16f,0);}
                company.effigy.uv=coords;company.effigy.colors=colors;
                Simplify(company.effigy,2);
            }finally{UnityEngine.Object.DestroyImmediate(statue);}
            var old=company.ironClips;
            company.ironClips=new AnimationClip[8];
            var source=Resources.Load<GameObject>("TrailCharacters/Gatekeeper");
            var motion=source.GetComponentInChildren<TrailMotion>(true);
            var serialized=new SerializedObject(motion);
            var actions=serialized.FindProperty("actions"); var clips=serialized.FindProperty("clips");
            for(int i=0;i<8;i++){
                string action=CourtCompany.Actions[i];
                if(i<2 || i>5){company.ironClips[i]=Clip(company.iron,"SentinelRig|"+(i==1?"Walk":action));continue;}
                int index=Enumerable.Range(0,actions.arraySize).First(j=>actions.GetArrayElementAtIndex(j).stringValue==action);
                var input=(AnimationClip)clips.GetArrayElementAtIndex(index).objectReferenceValue;
                var result=old!=null&&old.Length==8?old[i]:null;
                if(!result){result=new AnimationClip{name="Iron "+action,legacy=true};AssetDatabase.AddObjectToAsset(result,company);}
                Retarget(source,company.iron,input,result);company.ironClips[i]=result;
            }
            company.crimson=Strip(company.crimson,company.crimsonMesh,company.livery);
            company.iron=Strip(company.iron,company.ironMesh,company.livery);
            company.oathblade=Strip(company.oathblade,company.bladeMesh,company.livery);
            EditorUtility.SetDirty(company.livery);EditorUtility.SetDirty(company);AssetDatabase.SaveAssetIfDirty(company);
        }

        static GameObject Strip(GameObject source,Mesh mesh,Material livery)
        {
            var instance=UnityEngine.Object.Instantiate(source);
            try{
                var r=instance.GetComponentInChildren<Renderer>();
                if(r is SkinnedMeshRenderer skin)skin.sharedMesh=mesh;else r.GetComponent<MeshFilter>().sharedMesh=mesh;
                r.sharedMaterials=new[]{livery};foreach(var a in instance.GetComponentsInChildren<Animator>())UnityEngine.Object.DestroyImmediate(a);
                return PrefabUtility.SaveAsPrefabAsset(instance,Base+source.name+".prefab");
            }finally{UnityEngine.Object.DestroyImmediate(instance);}
        }
        // Keep a budgeted base mesh as well as progressively cheaper distance LODs.
        static void Simplify(Mesh mesh,int level)
        {
            MeshLodUtility.GenerateMeshLods(mesh,level);
            if(mesh.lodCount<=1)return;
            int[] indices=mesh.GetTriangles(0,Mathf.Min(level,mesh.lodCount-1),true);
            var pos=mesh.vertices;var normals=mesh.normals;var uv=mesh.uv;var colors=mesh.colors32;
            var weights=mesh.boneWeights;var bind=mesh.bindposes;var bounds=mesh.bounds;
            var map=new Dictionary<int,int>();var keep=new List<int>();
            for(int i=0;i<indices.Length;i++){
                int vertex=indices[i];if(!map.TryGetValue(vertex,out int j)){j=keep.Count;map.Add(vertex,j);keep.Add(vertex);}indices[i]=j;
            }
            mesh.Clear();mesh.indexFormat=keep.Count>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices=keep.Select(i=>pos[i]).ToArray();mesh.normals=keep.Select(i=>normals[i]).ToArray();
            mesh.uv=keep.Select(i=>uv[i]).ToArray();mesh.colors32=keep.Select(i=>colors[i]).ToArray();
            if(weights.Length!=0){mesh.bindposes=bind;mesh.boneWeights=keep.Select(i=>weights[i]).ToArray();}
            mesh.SetTriangles(indices,0);mesh.bounds=bounds;MeshLodUtility.GenerateMeshLods(mesh,3);
        }

        static Mesh AtlasMesh(GameObject model,Mesh output,CourtCompany company)
        {
            var renderer=model.GetComponentInChildren<Renderer>();var skin=renderer as SkinnedMeshRenderer;
            var input=skin?skin.sharedMesh:renderer.GetComponent<MeshFilter>().sharedMesh;
            if(!output){output=new Mesh{name=model.name+" atlas"};AssetDatabase.AddObjectToAsset(output,company);}
            var pos=input.vertices;var normals=input.normals;var uvs=input.uv;var weights=input.boneWeights;
            int wrist=skin?Array.FindIndex(skin.bones,b=>b.name=="Hand.R"):-1;
            var sourceBind=input.bindposes;float unit=wrist>=0?skin.bones[wrist].lossyScale.x:1;
            bool OpenHand(int idx)=>wrist>=0 && weights[idx].boneIndex0==wrist && weights[idx].weight0>.5f &&
                sourceBind[wrist].MultiplyPoint3x4(pos[idx]).y*unit>.022f;
            var vertices=new List<Vector3>();var normal=new List<Vector3>();var uv=new List<Vector2>();var colors=new List<Color32>();
            var bones=new List<BoneWeight>();var triangles=new List<int>();var mats=renderer.sharedMaterials;
            for(int s=0;s<input.subMeshCount;s++){
                var m=mats[s];int tile=Array.IndexOf(Tiles,m.mainTexture?m.mainTexture.name:"White");
                if(tile<0)throw new InvalidDataException(m.name);
                var tint=m.color;tint.a=m.name.Contains("Visor")||m.name.Contains("embers")?1:0;
                var map=new Dictionary<int,int>();
                var indices=input.GetTriangles(s);
                for(int n=0;n<indices.Length;n++){
                    if(n%3==0 && (OpenHand(indices[n])||OpenHand(indices[n+1])||OpenHand(indices[n+2]))){n+=2;continue;}
                    int idx=indices[n];
                    if(!map.TryGetValue(idx,out int dst)){
                        dst=vertices.Count;map.Add(idx,dst);vertices.Add(pos[idx]);normal.Add(normals[idx]);colors.Add(tint);
                        var t=uvs[idx];float u=Mathf.Clamp01(t.x),v=Mathf.Clamp01(t.y);
                        uv.Add(new Vector2((tile%4+.008f+.984f*u)/4,(1-tile/4+.008f+.984f*v)/2));
                        if(skin)bones.Add(weights[idx]);
                    }
                    triangles.Add(dst);
                }
            }
            output.Clear();output.indexFormat=vertices.Count>65535?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
            output.SetVertices(vertices);output.SetNormals(normal);output.SetUVs(0,uv);output.SetColors(colors);
            output.SetTriangles(triangles,0);
            if(skin){output.bindposes=input.bindposes;output.boneWeights=bones.ToArray();}
            output.bounds=input.bounds;Simplify(output,1);EditorUtility.SetDirty(output);return output;
        }

        static void Retarget(GameObject source,GameObject target,AnimationClip input,AnimationClip output)
        {
            var src=UnityEngine.Object.Instantiate(source);var dst=UnityEngine.Object.Instantiate(target);
            try{
                var driver=src.GetComponentInChildren<TrailMotion>(true).gameObject;
                var sourceBones=src.GetComponentInChildren<SkinnedMeshRenderer>(true).bones.ToDictionary(t=>t.name);
                var bones=dst.GetComponentInChildren<SkinnedMeshRenderer>(true).bones;
                Transform Match(Transform t){string n=t.name=="Base"?"Root":t.name=="Hips"?"Pelvis":t.name;return sourceBones.TryGetValue(n,out var s)?s:null;}
                var mapped=bones.Select(Match).ToArray();
                var sourceBind=mapped.Select(b=>b?b.rotation:Quaternion.identity).ToArray();
                var targetBind=bones.Select(b=>b.rotation).ToArray();
                var curves=new AnimationCurve[bones.Length,4];
                for(int b=0;b<bones.Length;b++)for(int c=0;c<4;c++)curves[b,c]=new AnimationCurve();
                int steps=Mathf.CeilToInt(input.length*24);output.ClearCurves();output.frameRate=24;
                for(int k=0;k<=steps;k++){
                    float time=k*input.length/steps;input.SampleAnimation(driver,time);
                    for(int b=0;b<bones.Length;b++){
                        if(!mapped[b])continue;
                        bones[b].rotation=mapped[b].rotation*Quaternion.Inverse(sourceBind[b])*targetBind[b];
                        var q=bones[b].localRotation;for(int c=0;c<4;c++)curves[b,c].AddKey(time,q[c]);
                    }
                }
                for(int b=0;b<bones.Length;b++)if(mapped[b]){
                    string path=AnimationUtility.CalculateTransformPath(bones[b],dst.transform);
                    for(int c=0;c<4;c++)output.SetCurve(path,typeof(Transform),"localRotation."+"xyzw"[c],curves[b,c]);
                }
                output.EnsureQuaternionContinuity();EditorUtility.SetDirty(output);
            }finally{UnityEngine.Object.DestroyImmediate(src);UnityEngine.Object.DestroyImmediate(dst);}
        }
    }
}

