using System.Threading.Tasks;

namespace MHK.Online
{
    /// <summary>Deletes or renames the logged-in account.</summary>
    public static class OnlineAccount
    {
        /// <summary>Deletes the account and logs out. Its runs stay on the leaderboards without a name unless <paramref name="deleteRuns"/> hides them.</summary>
        public static async Task<OnlineResult> Delete(string password, bool deleteRuns)
        {
            var r = await OnlineService.Call(MessageType.DeleteAccount, new DeleteAccountRequest { password = password ?? "", deleteRuns = deleteRuns }.Write, true);
            if (r.Ok) OnlineService.ForgetSession();
            return r;
        }

        /// <summary>Renames the account here and on its other connections. The server limits how often this is possible.</summary>
        public static async Task<OnlineResult> ChangeUsername(string username)
        {
            var r = await OnlineService.Call(MessageType.ChangeUsername, new ChangeUsernameRequest { username = username ?? "" }.Write, Account.Read, true);
            if (r.Ok) OnlineService.ApplyAccount(r.value);
            return r.result;
        }
    }
}
