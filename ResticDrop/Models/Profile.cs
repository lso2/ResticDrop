using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace ResticDrop.Models
{
    /// <summary>
    /// One repository and the settings for reaching it.
    ///
    /// A repository can be given two ways. UseUri true means RepoUriEnc holds a
    /// complete restic URI used verbatim, which covers sftp, S3 and anything
    /// else restic accepts. UseUri false means the URI is assembled from the
    /// separate fields, which removes the need to percent-encode by hand.
    ///
    /// Every field holding a password is encrypted before it reaches disk,
    /// including the URI, since a rest: URI carries the HTTP password inside it.
    /// </summary>
    [DataContract]
    public class Profile
    {
        [DataMember] public string Name { get; set; }

        [DataMember] public bool UseUri { get; set; }
        [DataMember] public string RepoUriEnc { get; set; }

        [DataMember] public string Server { get; set; }
        [DataMember] public string Port { get; set; }
        [DataMember] public string HttpUser { get; set; }
        [DataMember] public string HttpPassEnc { get; set; }

        [DataMember] public string RepoPassEnc { get; set; }
        [DataMember] public int LimitKiB { get; set; }
        [DataMember] public string HostTag { get; set; }

        public static Profile Create(string name)
        {
            return new Profile
            {
                Name = name,
                UseUri = false,
                RepoUriEnc = "",
                Server = "",
                Port = "8000",
                HttpUser = "",
                HttpPassEnc = "",
                RepoPassEnc = "",
                LimitKiB = 0,
                HostTag = Environment.MachineName
            };
        }

        public override string ToString() { return Name; }
    }

    /// <summary>
    /// The shape settings.json had before profiles existed: one repository,
    /// its fields at the top level.
    ///
    /// Kept so an existing installation keeps its server and passwords through
    /// the upgrade instead of opening to an empty form.
    /// </summary>
    [DataContract]
    public class LegacySettings
    {
        [DataMember] public bool UseUri { get; set; }
        [DataMember] public string RepoUriEnc { get; set; }
        [DataMember] public string Server { get; set; }
        [DataMember] public string Port { get; set; }
        [DataMember] public string HttpUser { get; set; }
        [DataMember] public string HttpPassEnc { get; set; }
        [DataMember] public string RepoPassEnc { get; set; }
        [DataMember] public int LimitKiB { get; set; }
        [DataMember] public string HostTag { get; set; }

        public bool HasRepository
        {
            get
            {
                return !string.IsNullOrEmpty(Server)
                    || !string.IsNullOrEmpty(RepoUriEnc)
                    || !string.IsNullOrEmpty(RepoPassEnc);
            }
        }

        public Profile ToProfile()
        {
            var p = Profile.Create("Default");
            p.UseUri = UseUri;
            p.RepoUriEnc = RepoUriEnc ?? "";
            p.Server = Server ?? "";
            p.Port = string.IsNullOrEmpty(Port) ? "8000" : Port;
            p.HttpUser = HttpUser ?? "";
            p.HttpPassEnc = HttpPassEnc ?? "";
            p.RepoPassEnc = RepoPassEnc ?? "";
            p.LimitKiB = LimitKiB;
            if (!string.IsNullOrEmpty(HostTag)) p.HostTag = HostTag;
            return p;
        }
    }

    /// <summary>
    /// Everything in settings.json. A list of repositories plus which one the
    /// window is pointed at.
    /// </summary>
    [DataContract]
    public class AppSettings
    {
        [DataMember] public string ActiveProfile { get; set; }
        [DataMember] public List<Profile> Profiles { get; set; }

        public static AppSettings Default()
        {
            var p = Profile.Create("Default");
            return new AppSettings
            {
                ActiveProfile = p.Name,
                Profiles = new List<Profile> { p }
            };
        }

        public Profile Active()
        {
            if (Profiles == null || Profiles.Count == 0)
            {
                Profiles = new List<Profile> { Profile.Create("Default") };
            }
            foreach (var p in Profiles)
            {
                if (p.Name == ActiveProfile) return p;
            }
            ActiveProfile = Profiles[0].Name;
            return Profiles[0];
        }

        public Profile ByName(string name)
        {
            if (Profiles == null) return null;
            foreach (var p in Profiles)
            {
                if (p.Name == name) return p;
            }
            return null;
        }
    }
}
