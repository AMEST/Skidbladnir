using System;
using System.IO;
using Skidbladnir.Storage.Abstractions;
using Skidbladnir.Storage.GridFS;
using Skidbladnir.Storage.S3;
using Skidbladnir.Storage.WebDav;
using WebDav;
using Xunit;
using FileInfo = Skidbladnir.Storage.Abstractions.FileInfo;

namespace Skidbladnir.Storage.Tests
{
    public class StorageExtensionsTests
    {
        [Theory]
        [InlineData("../secret.txt", "secret.txt")]
        [InlineData("a/../../b", "b")]
        [InlineData("a\\..\\..\\b", "b")]
        [InlineData("/a/b", "a/b")]
        [InlineData("./a/./b", "a/b")]
        [InlineData("a/b/", "a/b")]
        public void EscapePathNormalizesAndRemovesTraversal(string path, string expected)
        {
            var result = path.EscapePath().Replace('\\', '/');
            Assert.Equal(expected, result);
        }

        [Fact]
        public void EscapePathHandlesEmptyAndNull()
        {
            Assert.Equal("", "".EscapePath());
            Assert.Null(((string)null).EscapePath());
        }

        [Fact]
        public void StripPathRemovesLeadingSeparator()
        {
            Assert.Equal("a/b", "/a/b".StripPath());
            Assert.Equal("a/b", "\\a/b".StripPath());
            Assert.Equal("a/b", "a/b".StripPath());
        }

        [Fact]
        public void FileInfoNormalizesSeparatorsAndExposesFileName()
        {
            var info = new FileInfo("folder\\nested/file.txt", 10, DateTime.UtcNow);

            Assert.Equal("folder/nested/file.txt", info.FilePath);
            Assert.Equal("file.txt", info.FileName);
        }

        [Fact]
        public void GridFsPathNormalizationCollapsesSeparators()
        {
            Assert.Equal("/", "".NormilizePath());
            Assert.Equal("/a/b", "a//b".NormilizePath());
            Assert.Equal("/a/b", "\\a\\b".NormilizePath());
            Assert.Equal("/a/b", "//a//b//".NormilizePath());
        }

        [Fact]
        public void S3PathNormalizationCollapsesSeparators()
        {
            Assert.Equal("", "".NormalizePath());
            Assert.Equal("a/b", "/a//b".NormalizePath());
            Assert.Equal("a/b", "\\a\\b".NormalizePath());
            Assert.Equal("a/b", "/a/b/".NormalizePath());
        }

        [Fact]
        public void WebDavPathHelpersWork()
        {
            Assert.Equal("dir", "dir/file.txt".GetPathWithoutFileName());
            var resource = new WebDavResource.Builder()
                .WithContentLength(12)
                .WithLastModifiedDate(DateTime.UtcNow)
                .Build();
            var info = resource.ToFileInfo("dir/file.txt");
            Assert.Equal("dir/file.txt", info.FilePath);
            Assert.Equal(12, info.Size);
        }
    }
}
