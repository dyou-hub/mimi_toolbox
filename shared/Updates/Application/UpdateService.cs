using System;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Updates.Domain;

namespace MiniToolbox.Updates.Application
{
    public interface IUpdateFeed { Task<UpdateRelease> Read(UpdateIdentity identity, CancellationToken cancellation); }
    public interface IUpdateSettings { UpdatePreferences Load(); void Save(UpdatePreferences value); }
    public interface IUpdateInstaller { Task<string> Stage(UpdateIdentity identity, UpdateRelease release, IProgress<int> progress, CancellationToken cancellation); }
    public sealed class UpdateService
    {
        private readonly IUpdateFeed feed;
        private readonly IUpdateSettings settings;
        private readonly IUpdateInstaller installer;
        public UpdateIdentity Identity { get; private set; }
        public UpdatePreferences Preferences { get; private set; }
        public UpdateService(UpdateIdentity identity, IUpdateFeed feed, IUpdateSettings settings, IUpdateInstaller installer)
        { Identity = identity; this.feed = feed; this.settings = settings; this.installer = installer; Preferences = settings.Load(); }
        public async Task<UpdateRelease> Check(bool automatic, CancellationToken cancellation)
        {
            if (automatic && !Preferences.Due(DateTime.UtcNow)) return null;
            Preferences.LastAttemptUtc = DateTime.UtcNow; settings.Save(Preferences);
            // A fetch error propagates as unknown, never as "up to date".
            return await feed.Read(Identity, cancellation).ConfigureAwait(false);
        }
        public void SavePreferences(bool autoCheck, bool autoUpdate) { Preferences.AutoCheck = autoCheck; Preferences.AutoUpdate = autoUpdate; settings.Save(Preferences); }
        public Task<string> Stage(UpdateRelease release, IProgress<int> progress, CancellationToken cancellation)
        {
            if (!release.IsNewerThan(Identity)) throw new InvalidOperationException("不会安装相同版本或降级");
            return installer.Stage(Identity, release, progress, cancellation);
        }
    }
}
