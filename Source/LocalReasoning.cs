using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LocalPilot {
// Read-only calculations. Only consume a whole supported question. Never
// evaluate code or reuse a number extracted from a window or prior turn.
internal static class LocalReasoning {
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly string[] Small="zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty".Split(' ');
    const string Counts=@"^(?:i|we) (?:have|bought) (?<groups>[0-9]{1,7}) (?:boxes|bags|packs|sets|groups|cartons|rows|batches) (?:of|with) (?<each>[0-9]{1,7}) (?<item>[a-z]+)(?: each)?[.,]? "+
        @"(?:(?:then |and )?(?:i |we )?(?<change>give away|gave away|use|used|lose|lost|sell|sold|add|buy|get) (?<amount>[0-9]{1,7})(?: \k<item>)?[.,]? )+"+
        @"how many(?: \k<item>)? (?:remain|are left|do (?:i|we) have(?: left| now)?)$";

    internal static string Solve(string question){
        if(String.IsNullOrWhiteSpace(question)||question.Length>500)return null;
        string s=Dialogue.Clean(question).ToLowerInvariant();
        s=Regex.Replace(s,@"[?.] (?:give|return|answer with) only (?:the |a )?(?:number|result|answer)$","");
        s=Regex.Replace(s,@"\b[a-z]+\b",m=>{
            int i=Array.IndexOf(Small,m.Value);
            return i<0?m.Value:i.ToString(Inv);
        });
        var counts=Regex.Match(s,Counts,RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
        if(counts.Success){
            long total=Int64.Parse(counts.Groups["groups"].Value,Inv)*Int64.Parse(counts.Groups["each"].Value,Inv);
            var changes=counts.Groups["change"].Captures;
            for(int i=0;i<changes.Count;i++){
                long n=Int64.Parse(counts.Groups["amount"].Captures[i].Value,Inv);
                total+=Regex.IsMatch(changes[i].Value,"^(add|buy|get)$")?n:-n;
                if(total<0)return "Those quantities would leave a negative count. Check the amounts.";
            }
            return total.ToString(Inv);
        }
        s=Regex.Replace(s,@"^(?:what is|what's|how much is|calculate|compute|evaluate|work out) ","");
        s=s.Replace("multiplied by","*").Replace("times","*").Replace("divided by","/")
            .Replace("plus","+").Replace("minus","-").Replace('×','*').Replace('÷','/').Replace('−','-');
        if(!Regex.IsMatch(s,@"^[0-9.+*/() -]{1,160}$")||!Regex.IsMatch(s,@"[+*/-]"))return null;
        try{
            var reader=new Expression(s);
            decimal result=reader.Sum();
            return reader.End?result.ToString("G29",Inv):null;
        }catch(FormatException){return null;}
        catch(DivideByZeroException){return "Division by zero is undefined.";}
        catch(OverflowException){return "That calculation exceeds the local decimal range.";}
    }
    sealed class Expression {
        readonly string text;
        int offset;
        internal Expression(string s){text=s;}
        char Next {
            get{
                while(offset<text.Length&&text[offset]==' ')offset++;
                return offset==text.Length?'\0':text[offset];
            }
        }
        internal bool End{get{return Next=='\0';}}
        bool Take(char c){if(Next!=c)return false;offset++;return true;}
        internal decimal Sum(){
            decimal result=Product();
            while(true){
                if(Take('+'))result+=Product();
                else if(Take('-'))result-=Product();
                else return result;
            }
        }
        decimal Product(){
            decimal result=Value();
            while(true){
                if(Take('*'))result*=Value();
                else if(Take('/'))result/=Value();
                else return result;
            }
        }
        decimal Value(){
            bool negative=Take('-');
            decimal n;
            if(Take('(')){
                n=Sum();
                if(!Take(')'))throw new FormatException();
            }else{
                if(!Char.IsDigit(Next)&&Next!='.')throw new FormatException();
                int start=offset;
                while(offset<text.Length&&(text[offset]=='.'||Char.IsDigit(text[offset])))offset++;
                string raw=text.Substring(start,offset-start);
                if(raw.Length>28)throw new OverflowException();
                n=Decimal.Parse(raw,NumberStyles.AllowDecimalPoint,Inv);
            }
            return negative?-n:n;
        }
    }
}
}
