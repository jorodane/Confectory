internal sealed partial class Display
{
    // SDL GameController -> standard buttons and digital stick directions.
    // The public routes already contain the project's aliases and triggers.
    static readonly int[] PadButtons=[0,1,2,3,9,10,-1,-1,4,6,7,8,11,12,13,14,5];
    readonly List<(string Code,int Button,int Axis,int Sign)> padInputs=[];
    readonly Dictionary<string,bool> previous=new();
    nint controller;

    void SetupPad()
    {
        void Bind(string code,int button,int axis,int sign)
        {
            if(routes.ContainsKey(code)||routes.ContainsKey("released:"+code)||routes.ContainsKey("held:"+code))
                padInputs.Add((code,button,axis,sign));
        }
        for(int i=0;i<PadButtons.Length;i++)Bind("GamepadButton"+i,PadButtons[i],i-2,1);
        for(int i=0;i<4;i++)
        {
            Bind("GamepadAxis"+i+"Negative",-1,i,-1);
            Bind("GamepadAxis"+i+"Positive",-1,i,1);
        }
        if(padInputs.Count>0&&SDL_InitSubSystem(0x2000)<0)padInputs.Clear();
    }
    void ResetPad()
    {
        foreach(var input in padInputs)Up(input.Code,false);
        previous.Clear();
        if(controller!=0)SDL_GameControllerClose(controller);
        controller=0;
    }
    void SamplePad()
    {
        if(padInputs.Count==0)return;
        if(SDL_NumJoysticks()!=1||SDL_IsGameController(0)==0)
        {
            if(controller!=0)ResetPad();
            return;
        }
        if(controller!=0&&SDL_GameControllerGetAttached(controller)==0)ResetPad();
        if(controller==0)controller=SDL_GameControllerOpen(0);
        if(controller==0)return;
        foreach(var input in padInputs)
        {
            bool known=previous.TryGetValue(input.Code,out bool was);
            bool active=input.Button>=0?SDL_GameControllerGetButton(controller,input.Button)!=0:
                input.Sign*SDL_GameControllerGetAxis(controller,input.Axis)>=(was ? .45 : .65)*32767;
            previous[input.Code]=active;
            // Initial levels, focus recovery and attachment are not edges.
            if(!known||active==was)continue;
            if(active)Press(input.Code,0);
            else Up(input.Code);
        }
    }
}
