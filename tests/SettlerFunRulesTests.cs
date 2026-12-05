using System;
namespace ValheimNpcCompanions.Tests
{
    public static class SettlerFunRulesTests
    {
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        public static void Run()
        {
            Check(SettlerAnimationRules.Supported("Trigger"), "native dance and cheer triggers are supported");
            Check(SettlerAnimationRules.Supported("Bool"), "native sitting booleans remain supported");
            Check(!SettlerAnimationRules.Supported("Float") && !SettlerAnimationRules.Supported("Int") && !SettlerAnimationRules.Supported(null), "non-emote parameter types rejected");
            Check(SettlerFunRules.CanOrder(true, true, false, false), "nearby host can order an act");
            Check(!SettlerFunRules.CanOrder(false, true, false, false), "guest cannot trigger hidden actions");
            Check(!SettlerFunRules.CanOrder(true, false, false, false), "remote host act rejected");
            Check(!SettlerFunRules.CanOrder(true, true, true, false), "editing or transfer blocks act");
            Check(!SettlerFunRules.CanOrder(true, true, false, true), "defense blocks act");
            Check(SettlerFunRules.ValidPhrase("Your inventory has been judged. Mostly wood."), "plain phrase allowed");
            Check(!SettlerFunRules.ValidPhrase("") && !SettlerFunRules.ValidPhrase("  "), "empty phrase rejected");
            Check(!SettlerFunRules.ValidPhrase("<size=90>hello</size>") && !SettlerFunRules.ValidPhrase("hello\nworld"), "format/control injection rejected");
            Check(SettlerFunRules.ValidPhrase(new string('a',120)) && !SettlerFunRules.ValidPhrase(new string('a',121)), "phrase length bounded");
            Check(SettlerFunRules.Duration("follow") == 60 && SettlerFunRules.Duration("dance") == 8 && SettlerFunRules.Duration("cheer") == 4, "acts have bounded lifetimes");
            Check(!SettlerFunRules.ValidAction("attack") && !SettlerFunRules.ValidAction("dropcargo"), "supported acts only");
            Check(SettlerFunRules.MayRestore(3,3) && !SettlerFunRules.MayRestore(4,3), "newer normal settings take precedence over act restoration");
            Check(SettlerFunRules.ReturnHome(true, 20f), "settler following away from base returns home when resuming");
            Check(!SettlerFunRules.ReturnHome(true, 5f), "settler already at home immediately rescans storage");
            Check(!SettlerFunRules.ReturnHome(false, 20f), "missing home cannot create a return trip");
            Check(SettlerFunRules.DanceDue(true,true,false,false,100,90), "idle rested settler can dance occasionally");
            Check(!SettlerFunRules.DanceDue(false,true,false,false,100,90), "work interrupts idle dancing");
            Check(!SettlerFunRules.DanceDue(true,false,false,false,100,90), "walking to seat is not a dance opportunity");
            Check(!SettlerFunRules.DanceDue(true,true,true,false,100,90), "pending seat claim not interrupted");
            Check(!SettlerFunRules.DanceDue(true,true,false,true,100,90), "active dance is not restarted");
            Check(!SettlerFunRules.DanceDue(true,true,false,false,80,90), "dance interval respected");
        }
    }
}
