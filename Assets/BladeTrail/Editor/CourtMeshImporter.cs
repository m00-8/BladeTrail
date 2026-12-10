using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace BladeTrail.Editors
{
    [ScriptedImporter(2,"icourt")]
    public sealed class CourtMeshImporter : ScriptedImporter
    {
        const string ShaderPath = "Assets/BladeTrail/Boss/Gatekeeper/CourtMasonry.shader";
        static string AtlasPath(string courtPath) =>
            Path.GetDirectoryName(courtPath).Replace('\\', '/') + "/CourtAtlas.png";

        static string[] GatherDependenciesFromSourceFile(string assetPath) =>
            new[] { ShaderPath, AtlasPath(assetPath) };

        public override void OnImportAsset(AssetImportContext ctx)
        {
            string texturePath = AtlasPath(ctx.assetPath);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (!shader || !atlas)
            {
                ctx.LogImportError($"Could not load court material asset: {(!shader ? ShaderPath : texturePath)}");
                return;
            }
            var mat = new Material(shader) { name = "Moonlit limestone", mainTexture = atlas };
            ctx.AddObjectToAsset("Stone",mat);
            var root=new GameObject("Igris court");ctx.AddObjectToAsset("Court",root);
            using(var r=new BinaryReader(File.OpenRead(ctx.assetPath))){
                int count=r.ReadInt32();
                for(int k=0;k<count;k++){
                    string name=r.ReadString();var node=new GameObject(name);
                    node.transform.SetParent(root.transform,false);
                    node.transform.localPosition=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    int nv=r.ReadInt32(),ni=r.ReadInt32();var pos=new Vector3[nv];var uv=new Vector2[nv];var col=new Color32[nv];
                    for(int i=0;i<nv;i++){pos[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());col[i]=new Color32(r.ReadByte(),r.ReadByte(),r.ReadByte(),r.ReadByte());}
                    var indices=new int[ni];for(int i=0;i<ni;i++)indices[i]=r.ReadInt32();
                    var mesh=new Mesh{name=name,indexFormat=nv>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                    mesh.vertices=pos;mesh.uv=uv;mesh.colors32=col;mesh.triangles=indices;mesh.RecalculateBounds();
                    ctx.AddObjectToAsset(name,mesh);node.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var mr=node.AddComponent<MeshRenderer>();mr.sharedMaterial=mat;mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;
                }
            }
            ctx.SetMainObject(root);
        }
        // Keep the original fortress facade, buttresses, roofline and gate surround.
        // Only the interior behind the vestibule is replaced. Compact the source vertex streams.
        public static string BakeShell()
        {
            var src=GameObject.Find("The Star Gate").GetComponent<MeshFilter>().sharedMesh;
            var vs=src.vertices;var ns=src.normals;var us=src.uv;var cs=src.colors32;var u2=src.uv2;
            var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();
            var colors=new List<Color32>();var lightmap=new List<Vector2>();
            var mapped=new Dictionary<int,int>();var parts=new List<int>[src.subMeshCount];
            int Map(int i){
                if(mapped.TryGetValue(i,out int n))return n;
                n=vertices.Count;mapped.Add(i,n);vertices.Add(vs[i]);
                if(ns.Length!=0)normals.Add(ns[i]);if(us.Length!=0)uv.Add(us[i]);
                if(cs.Length!=0)colors.Add(cs[i]);if(u2.Length!=0)lightmap.Add(u2[i]);return n;
            }
            for(int s=0;s<parts.Length;s++){
                var ix=src.GetTriangles(s);var dst=parts[s]=new List<int>();
                for(int j=0;j<ix.Length;j+=3){
                    var c=(vs[ix[j]]+vs[ix[j+1]]+vs[ix[j+2]])/3;
                    if(c.z>84.7f && Mathf.Abs(c.x)<13.75f && c.z<116.25f && c.y<16.95f)continue;
                    dst.Add(Map(ix[j]));dst.Add(Map(ix[j+1]));dst.Add(Map(ix[j+2]));
                }
            }
            const string path="Assets/BladeTrail/Boss/Gatekeeper/Resources/IgrisCourt/OuterKeep.asset";
            var m=AssetDatabase.LoadAssetAtPath<Mesh>(path);bool fresh=!m;if(fresh)m=new Mesh();
            m.Clear();m.name="MountainPass outer keep";m.indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16;
            m.SetVertices(vertices);m.SetNormals(normals);m.SetUVs(0,uv);if(lightmap.Count>0)m.SetUVs(1,lightmap);
            if(colors.Count>0)m.SetColors(colors);m.subMeshCount=parts.Length;
            for(int i=0;i<parts.Length;i++)m.SetTriangles(parts[i],i);
            if(fresh)AssetDatabase.CreateAsset(m,path);else{EditorUtility.SetDirty(m);AssetDatabase.SaveAssetIfDirty(m);}
            return vertices.Count+" shell vertices";
        }
    }
}
