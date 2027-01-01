using System.Collections.Generic;
using System.Threading.Tasks;

namespace MHK.Online
{
    /// <summary>Requests for moderators. The server answers other accounts with <see cref="Status.Forbidden"/>.</summary>
    public static class OnlineModeration
    {
        /// <summary>Hides a run from other players. Moderators and the owner can see the reason.</summary>
        public static Task<OnlineResult> HideRun(long runId, string reason) =>
            OnlineService.Call(MessageType.ModHideRun, new IdRequest { id = runId, reason = Reason(reason) }.Write, true);

        public static Task<OnlineResult> UnhideRun(long runId) =>
            OnlineService.Call(MessageType.ModUnhideRun, new IdRequest { id = runId }.Write, true);

        /// <summary>Disables an account, ends its sessions and shows the player the reason. This does not work on moderators.</summary>
        public static Task<OnlineResult> DisableAccount(long accountId, string reason) =>
            OnlineService.Call(MessageType.ModDisableAccount, new IdRequest { id = accountId, reason = Reason(reason) }.Write, true);

        public static Task<OnlineResult> EnableAccount(long accountId) =>
            OnlineService.Call(MessageType.ModEnableAccount, new IdRequest { id = accountId }.Write, true);

        /// <summary>Lists reported runs, starting with the ones that have the most reports.</summary>
        public static Task<OnlineResult<(int total, List<RunEntry> runs)>> ListFlagged(int offset, int limit, bool includeHidden)
        {
            var request = new ModListFlaggedRequest
            {
                offset = offset < 0 ? 0 : offset, limit = (ushort)(limit < 1 ? 1 : limit > LeaderboardPage.MaxLimit ? LeaderboardPage.MaxLimit : limit),
                includeHidden = includeHidden,
            };
            return OnlineService.Call(MessageType.ModListFlagged, request.Write, ModListFlaggedRequest.ReadAnswer, true);
        }

        /// <summary>Lists all reports about a run, including ignored ones.</summary>
        public static Task<OnlineResult<List<RunReport>>> RunReports(long runId) =>
            OnlineService.Call(MessageType.ModRunReports, new IdRequest { id = runId }.Write, ListAnswers.ReadReports, true);

        public static Task<OnlineResult<ModAccountInfo>> GetAccount(long accountId) =>
            OnlineService.Call(MessageType.ModGetAccount, new IdRequest { id = accountId }.Write, ModAccountInfo.Read, true);

        /// <summary>Lists the hidden runs of a board, or of every board if the id is 0. The last hidden run comes first.</summary>
        public static Task<OnlineResult<(int total, List<RunEntry> runs)>> ListHidden(long boardId, int offset, int limit)
        {
            var request = new IdPageRequest
            {
                id = boardId, offset = offset < 0 ? 0 : offset, limit = (ushort)(limit < 1 ? 1 : limit > LeaderboardPage.MaxLimit ? LeaderboardPage.MaxLimit : limit),
            };
            return OnlineService.Call(MessageType.ModListHidden, request.Write, ModListFlaggedRequest.ReadAnswer, true);
        }

        static string Reason(string reason) => OnlineTimeTrials.Clip(reason?.Trim(), ModAccountInfo.MaxReason);
    }
}
