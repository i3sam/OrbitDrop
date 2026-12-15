using OrbitDrop.Core;
using Xunit;

namespace OrbitDrop.Tests;

/// <summary>1.0 · Failure cards say what happened, plainly, with what to do.</summary>
public class PlainErrorTests
{
    [Theory]
    [InlineData("The process cannot access the file 'C:\\x\\a.docx' because it is being used by another process.", "Another app has this file open")]
    [InlineData("Access to the path 'C:\\Program Files\\x.png' is denied.", "Windows won't let OrbitDrop write there")]
    [InlineData("The PDF document is protected with an encryption not supported by PDFsharp.", "This file has a password")]
    [InlineData("Could not find file 'C:\\Users\\me\\Desktop\\gone.jpg'.", "The file isn't there any more")]
    [InlineData("There is not enough space on the disk. : 'D:\\out.mp4'", "There isn't enough space on the drive")]
    [InlineData("0xC00D36C4", "Windows can't read this video or sound file")]
    [InlineData("Exception of type 'System.OutOfMemoryException' was thrown.", "This file is too big to do in one go")]
    [InlineData("Object reference not set to an instance of an object. at OrbitDrop.Tools.Foo.Bar()", "Something went wrong with this file")]
    [InlineData("", "Something went wrong with this file")]
    public void Technical_messages_become_plain(string raw, string starts) => Assert.StartsWith(starts, PlainError.For(raw));

    [Theory]
    [InlineData("This file is damaged, or a kind of DDS OrbitDrop can't read.")]
    [InlineData("That's too much text for one QR code (up to 1200 characters).")]
    [InlineData("Not a web link.")]
    public void Messages_that_are_already_plain_stay_as_they_are(string plain) => Assert.Equal(plain, PlainError.For(plain));
}
