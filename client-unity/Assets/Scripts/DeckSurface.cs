using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    // Painter order runs from the hinged cap through the fan and medallion to the front pocket.
    // Coordinates are in a 280-unit square, with positive depth going away from the viewer.
    public sealed class DeckSurface : RawImage
    {
        public enum Part { Shell, Cap, Cards, Rim, Hero, Pocket, Trim }
        public Part part;
        public float phase;
        VertexHelper mesh;
        float lift, fan, rise, sine, cosine, sx, sy, uScale, vScale;
        static readonly Color Gold = new Color32(226,181,104,255);
        static readonly Color Leather = new Color32(27,24,35,255);
        static readonly Color Shadow = new Color32(10,9,17,255);
        static readonly Color Bronze = new Color32(101,66,34,255);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            mesh = vh;
            mesh.Clear();
            lift = Mathf.SmoothStep(0,1,phase/.61f) + .024f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((phase-.61f)/.39f));
            fan = Mathf.SmoothStep(0,1,(phase-.21f)/.61f);
            rise = Mathf.SmoothStep(0,1,(phase-.32f)/.64f);
            sine = Mathf.Sin(1.49f*lift);
            cosine = Mathf.Cos(1.49f*lift);
            sx = .255f - .066f*lift;
            sy = .18f;
            float aspect = texture ? (float)texture.width / texture.height : 1;
            float frame = part == Part.Hero ? 1 : 228f/170;
            uScale = Mathf.Min(1,frame/aspect);
            vScale = Mathf.Min(1,aspect/frame);
            switch (part)
            {
                case Part.Shell: Shell(); break;
                case Part.Cap: Wrap(true); break;
                case Part.Cards: if (fan > 0) Cards(); break;
                case Part.Rim: if (rise > 0) Disc(false); break;
                case Part.Hero: if (rise > 0) Disc(true); break;
                case Part.Pocket: Wrap(false); break;
                case Part.Trim: Trim(); break;
            }
            mesh = null;
        }

        Vector2 P(float x, float z, float depth = 0)
        {
            return new Vector2(x + (depth-44)*sx, z + sy*depth - .024f*x) * (1 + .022f*lift);
        }

        Vector2 Lid(float x, float z, float depth = 0)
        {
            float dz = z+18, reach = 88-depth;
            return P(x, -18 + 22*lift + reach*sine + dz*cosine, 88 - reach*cosine + dz*sine);
        }

        void V(Vector2 p, Color tint, float u=0, float v=0)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = new Vector3(p.x,p.y,0);
            vertex.color = tint*color;
            vertex.uv0 = new Vector4(u,v,0,0);
            mesh.AddVert(vertex);
        }

        void Face()
        {
            int i=mesh.currentVertCount-4;
            mesh.AddTriangle(i,i+1,i+2);
            mesh.AddTriangle(i,i+2,i+3);
        }

        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color low,Color high)
        {
            V(a,low);V(b,low);V(c,high);V(d,high);Face();
        }

        void Stroke(Vector2 a,Vector2 b,float width,Color tint)
        {
            Vector2 v = b-a;
            Vector2 r = new Vector2(-v.y,v.x).normalized*(width*.5f);
            Quad(a-r,b-r,b+r,a+r,tint,tint);
        }

        void Shell()
        {
            Quad(P(-114,-114),P(114,-114),P(114,-18,88),P(-114,-18,88),Shadow,Leather);
            Quad(P(114,-114),P(114,-114,88),P(114,-18,88),P(114,-18),Shadow,Leather);
            Quad(P(-114,-18),P(114,-18),P(114,-18,88),P(-114,-18,88),Shadow,Shadow);
            Quad(Lid(-114,-18),Lid(114,-18),Lid(114,-18,88),Lid(-114,-18,88),Leather,Shadow);
            Quad(Lid(114,-18),Lid(114,-18,88),Lid(114,56,88),Lid(114,56),Leather,Shadow);
            if (sine < sy*cosine)
            {
                Quad(Lid(-114,56),Lid(114,56),Lid(114,56,88),Lid(-114,56,88),Leather,new Color32(69,58,58,255));
                Stroke(Lid(-111,56,83),Lid(111,56,83),1,Bronze);
                Stroke(Lid(-74,56,44),Lid(74,56,44),1,Gold);
                Quad(Lid(-13,56,44),Lid(0,56,15),Lid(13,56,44),Lid(0,56,73),Bronze,Gold);
            }
            else
                Quad(Lid(-114,56),Lid(114,56),Lid(114,56,88),Lid(-114,56,88),Shadow,Leather);
            Stroke(P(114,-66,14),P(114,-42,44),1.5f,Gold);
            Stroke(P(114,-42,44),P(114,-66,74),1.5f,Gold);
            Stroke(P(114,-66,74),P(114,-90,44),1.5f,Bronze);
            Stroke(P(114,-90,44),P(114,-66,14),1.5f,Bronze);
        }

        static float Seam(float x) { float t=x/114f;return -36+18*t*t*t*t; }

        void Ink(bool lid,float x,float z,float light)
        {
            V(lid ? Lid(x,z) : P(x,z),new Color(light,light,light,1),.5f+x*uScale/228,.5f+(z+29)*vScale/170);
        }

        void Wrap(bool lid)
        {
            for(int i=0;i<24;i++)
            {
                float a=-114+9.5f*i,b=a+9.5f;
                Ink(lid,a,lid?Seam(a)+1:-114,lid?.94f:.63f);
                Ink(lid,b,lid?Seam(b)+1:-114,lid?.94f:.63f);
                Ink(lid,b,lid?56:Seam(b),1);
                Ink(lid,a,lid?56:Seam(a),1);
                Face();
            }
        }

        void Trim()
        {
            for(int i=0;i<24;i++)
            {
                float x=-114+9.5f*i,y=x+9.5f;
                Stroke(P(x,Seam(x)),P(y,Seam(y)),1.7f,Gold);
                if(fan==0)Stroke(Lid(x,Seam(x)+1),Lid(y,Seam(y)+1),1,Shadow);
            }
            Stroke(P(-114,-114),P(114,-114),2,Bronze);
        }

        void Cards()
        {
            for(int i=-1;i<=1;i++)
            {
                float angle=-i*.15f*fan;
                var right=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*57;
                var up=new Vector2(-right.y,right.x)*1.4f;
                var center=P(i*37*fan,-126+(140-6*i*i)*fan,35-8*i);
                var shade=Color.Lerp(new Color(.5f,.5f,.5f),Color.white,(i+1)*.42f);
                // Clip the buried end of the card inside the pocket while it rises.
                float cut = Mathf.Clamp01((-91 - center.y + up.y)/(2*up.y));
                var bottom = center + up*(2*cut-1);
                V(bottom-right,shade,0,cut);V(bottom+right,shade,1,cut);
                V(center+right+up,Color.white,1,1);V(center-right+up,Color.white,0,1);
                Face();
            }
        }

        void Disc(bool hero)
        {
            float radius=(hero?38:41)*(.8f+.2f*rise);
            var center=P(-54,-74+83*rise,7);
            V(center,GoldFor(hero,0),.5f,.5f);
            for(int i=0;i<=48;i++)
            {
                float a=i*Mathf.PI/24;
                var r=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                V(center+r*radius,GoldFor(hero,r.y),.5f+.5f*r.x*uScale,.5f+.5f*r.y*vScale);
                if(i>0) mesh.AddTriangle(0,i,i+1);
            }
        }
        static Color GoldFor(bool hero,float y) { return hero?Color.white:Color.Lerp(Bronze,Gold,.6f+.4f*y); }
    }
}
