using UnityEngine;
namespace EpochOfWar.Combat
{
    // Each attacker owns its own impact zones. Their clocks use scaled game time.
    public sealed class AttackCue
    {
        public enum Style { Default, Sightline, Ring, Flag }
        Style style;

        internal static void ApplyStyle(SpriteRenderer renderer, Style style, float scaleX, Color tint)
        {
            float scaleY = 1;
            switch (style)
            {
                case Style.Sightline:
                    scaleY = .40f;
                    tint.a = .72f;
                    break;
                case Style.Ring:
                    scaleX = scaleY = .58f;
                    tint.a = .72f;
                    break;
                case Style.Flag:
                    scaleX = scaleY = .45f;
                    tint.a = .85f;
                    break;
            }
            renderer.transform.localScale = new Vector3(scaleX, scaleY, 1);
            renderer.color = tint;
        }

        SpriteRenderer view;
        Sprite[] frames;
        float start,end;
        Vector3 center;
        float width;
        public bool Visible=>view && view.enabled;
        public bool ContainsX(float x) => Mathf.Abs(x - center.x) <= width * 0.5f;
        public void Clear(){if(view)view.enabled=false;}
        public void Show(Transform owner,Sprite[] sprites,float x,float y,float width,float duration,bool left=false,int layer=8,Style style=Style.Default)
        {
            if(!view){
                view=new GameObject("Impact preview").AddComponent<SpriteRenderer>();
                view.transform.SetParent(owner,false);
                view.sortingLayerName="Play";
            }
            view.sortingOrder=layer;
            center=new Vector3(x,y,0);
            this.width=width;
            this.style=style;
            view.flipX=left;
            frames=sprites;start=Time.time;end=start+duration;
            view.enabled=true;Tick();
        }
        public void Tick(){
            if(!Visible)return;
            float t=Mathf.InverseLerp(start,end,Time.time);
            view.sprite=frames[Mathf.Min(frames.Length-1,(int)(t*frames.Length))];
            Bounds bounds=view.sprite.bounds;
            float parentScale=Mathf.Abs(view.transform.parent.lossyScale.x);
            ApplyStyle(view, style, width / (bounds.size.x * parentScale),
                Color.Lerp(Color.white, new Color(1,.36f,.14f), t));
            float centerOffset=(view.flipX?-1f:1f)*bounds.center.x*width/bounds.size.x;
            view.transform.position=center-Vector3.right*centerOffset;
        }
    }
}
