using System;
using UnityEngine;

// Shared exact tutorial HUD, drawn in a 1280 x 720 reference layout.
public static class ForestAcornHUD
{
    static Texture2D icon, heart;
    static GUIStyle main, small, body, instruction;
    static void Init()
    {
        if (icon == null) { icon = new Texture2D(2,2,TextureFormat.RGBA32,false); icon.LoadImage(Convert.FromBase64String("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")); icon.filterMode=FilterMode.Bilinear; icon.hideFlags=HideFlags.HideAndDontSave; }
        if (heart == null) { heart = new Texture2D(2,2,TextureFormat.RGBA32,false); heart.LoadImage(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAEAAAABACAYAAACqaXHeAAAFG0lEQVR4nO2av24bRxDGf0PSgmwHMiSocIogafIOCeAURuwikh2lc50ipd25tGM/Rx4hjSPZMKAihVM48CukSZAiheTISvxXJPWl2Fnf6ngUSfHuSCr8gAWPt7sz883+mb3dhTnmmGOOOeb438JOWlFSrNvwlKIDYGY6qfw+ulq5rENPpekayhhJeUP6lW0lxk+lrqEruPCmmXX8/5JnfQZ8TmiJBnAA/AC8NbOXaf1hWylfVtIHwCLwHbCQ6HoK/ApgZv942RbQLbVHSGomzyuS7knalbSvYvwraUfS95JWi+QMqWvVZey4zCLsuy33JK2MomtY8o0oMCGex0GS2gXO2IwGHWdYWsbr5Em3c7ryiI5opraPQ/6M/16VtJ0z5NBTEWJe6oxtSVdcXs+4ju8kXSlJ19WUw0nIm/9elPTaBb87xpB+SI3rSlpzuWlXjy225mVS4qPqeufPryVdTLmMQj4atK7QrdqSOiMak0fbyXUkXYp6El2XPK+r3mE0KjouY1fSet7hKXo8o8xby8CfwDmyWXdcdAix/BfgK+Ctv18EHgNfJGXGRbT5NfARsAe964UiUi0vdBM4SwhrZZCHQKxNIHrbzLpm1gVu+7s25ZCHLCSfBW46px7ZR3qAPP4qhJPfCL2gp9yYkKd94GN/9wdwwfWUrQtC639qZn8rt8bIt2zLx8otYIXQHcs0CJfXJTj3W0/L/q4KXR0Cl1vOrZUvABxp/RbwF7BK8GDZRqU48N+FCnVEDrvAh2bWSXtB2gPi85fAEtW0SB4LVEsesh63ROAGCe8iB1wmW29XjTgfVI1DAqfL/v8976IZ91UNBkVU3cPy6OFWVnibWRQ54HztVtSHHm6pA+KY/xl443n17LJUCxG4vCFwg2R+KwqDC4RFyiLVh8E6EDm8BS6Y2UG/MBg/GJrAM69YRySoGocELs+AZv6j6L0DokfM7A1wh9lv+RQG3HFu9F0Km1lXUtPMngDbhN7QrdPSktElcNg2syfO7QifoijQ8E/ix4SuM+sOEPDYOfXwPW4/YBX4nXL3A+pEuh/wCeFbYPB+gBdomNkOcIPwNRUnkllBnMA7wA3n0ijaKu870cXxIuk6sEnYrDjZBmP9iLZ+bWZbRWM/om+3dvJnzGwL2HKB7UrMLReR/JaTP9OPPAwIdT4fxLj5AFhnuntCtO0R8I2/O/aUaGCsdyfE9BPT64SU/Ab+qT3oiGzgzJ4IkAt+xPQNhyLyQ50YDxXazCwuiafRCf3Il7+Ml9Tw1JT0MDmEmBSi7ocKNjU07nngCE5oKRxgSuE0Z9RjrHFwqOwIbdNtqZ584gRTdmp8XdmxV7fA2LIR9bQV1iixUer/eNPRM8SOqndClN/RgDO/Op0Qj9CjE6Rq5oVU9nqqe+JInLAm6XkFToiynis7Xp8O8hHKhsOKsghRdItjVEQZD+VXYDTpbt8POnrFpQwnpOQHXrGZCqi8tUL9Mb4sqHitMOyVl/RKTf0xvizo6FphIyE3jAMkacPrTibGl4GcEx6o//W2iJj/wOvMLvkId8KCP99PiBaRl6T7XnZh5slHuBOaks5L2lK2mouIq8gtL9M8NeQjkqFwTtIrJ54unV9JOpeWPXVQFs6uSXrpLd/x52ueN91xflwoWzbfTYbA3TTvVCOZD5YlvfC0PKlxX9alxKHhR/ANM9uT9KO/29OA7euqULsDcngxYf2ThaRFSYuTtmOOScEnxNO14JljxvAf/z4rz155MQkAAAAASUVORK5CYII=")); heart.hideFlags=HideFlags.HideAndDontSave; heart.filterMode=FilterMode.Bilinear; }
        if (main != null) return;
        body=new GUIStyle(GUI.skin.label){fontSize=21,alignment=TextAnchor.MiddleCenter,wordWrap=true}; body.normal.textColor=GameUIStyle.Cream;
        instruction=new GUIStyle(body){fontSize=25,fontStyle=FontStyle.Bold,wordWrap=true};
        main=new GUIStyle(body){fontSize=27,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft,wordWrap=false};
        small=new GUIStyle(body){fontSize=16,alignment=TextAnchor.MiddleLeft,wordWrap=false}; small.normal.textColor=GameUIStyle.Muted;
    }
    static void Panel(Rect r,Color c,float radius=12f) { GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0f,c,0f,radius); }
    static void Card(Rect r) { Panel(r,GameUIStyle.CardEdge); Panel(new Rect(r.x+2,r.y+2,r.width-4,r.height-4),GameUIStyle.CardBg,10f); }
    // Defaults retain the old HUD behaviour in Thorn Trunks.
    static void DrawOutlined(Rect r,string text,Color foreground,Color outline)
    {
        instruction.normal.textColor=outline;
        const float thickness=1.8f;
        for(int i=0;i<8;i++) {
            float a=i*Mathf.PI*.25f;
            GUI.Label(new Rect(r.x+Mathf.Cos(a)*thickness,r.y+Mathf.Sin(a)*thickness,r.width,r.height),text,instruction);
        }
        instruction.normal.textColor=foreground;
        GUI.Label(r,text,instruction);
    }
    static void DrawHearts(float hp)
    {
        Color old=GUI.color;
        for(int i=0;i<3;i++) {
            var r=new Rect(17+i*38,16,34,34);
            GUI.color=GameUIStyle.Ink;
            GUI.DrawTexture(new Rect(r.x-2,r.y-2,r.width+4,r.height+4),heart,ScaleMode.StretchToFill,true);
            GUI.color=GameUIStyle.Cream;
            GUI.DrawTexture(r,heart,ScaleMode.StretchToFill,true);
            GUI.color=Color.Lerp(new Color(.35f,.25f,.25f),new Color(.84f,.30f,.24f),Mathf.Clamp01(hp-i));
            GUI.DrawTexture(new Rect(r.x+2,r.y+2,r.width-4,r.height-4),heart,ScaleMode.StretchToFill,true);
        }
        GUI.color=old;
    }
    public static void Draw(int collected,int total,string local,string hint,bool tutorialTop=false,bool inside=false,float mazeHealth=-1f)
    {
        if(Event.current.type!=EventType.Repaint) return;
        var old=GUI.matrix; var c=GUI.color; var cc=GUI.contentColor; int d=GUI.depth;
        try {
            GUI.color=GUI.contentColor=Color.white; GUI.depth=-100;
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);
            GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1280*scale)*.5f,(Screen.height-720*scale)*.5f,0),Quaternion.identity,new Vector3(scale,scale,1)); Init();
            float h=string.IsNullOrEmpty(local)?49:68;
            var r=new Rect(1092,14,174,h); Card(r);
            GUI.DrawTexture(new Rect(r.x+9,r.y+(h-37)*.5f,37,37),icon,ScaleMode.ScaleToFit,true);
            GUI.Label(new Rect(r.x+54,r.y+3,112,40),$"{Mathf.Clamp(collected,0,total)}/{total}",main);
            if(!string.IsNullOrEmpty(local)) GUI.Label(new Rect(r.x+55,r.y+38,112,24),local,small);
            if(mazeHealth>=0f) DrawHearts(mazeHealth);
            if(!string.IsNullOrEmpty(hint) && tutorialTop) {
                // Symmetric reserved side columns keep the instruction centred
                // and prevent overlap with either the hearts or acorn counter.
                float w=860f;
                float hh=Mathf.Max(36f,instruction.CalcHeight(new GUIContent(hint),w)+8f);
                var hr=new Rect((1280-w)*.5f,16,w,hh);
                DrawOutlined(hr,hint,inside?GameUIStyle.Cream:GameUIStyle.Ink,
                    inside?GameUIStyle.Ink:GameUIStyle.Cream);
            } else if(!string.IsNullOrEmpty(hint)) {
                float w=Mathf.Clamp(body.CalcSize(new GUIContent(hint)).x+44,170,1000);
                float hh=Mathf.Max(48,body.CalcHeight(new GUIContent(hint),w-30)+18);
                var hr=new Rect((1280-w)*.5f,704-hh,w,hh); Card(hr);
                GUI.Label(new Rect(hr.x+15,hr.y,hr.width-30,hr.height),hint,body);
            }
        } finally { GUI.matrix=old; GUI.color=c; GUI.contentColor=cc; GUI.depth=d; }
    }
}
