package com.namulabs.midias

import com.namulabs.midias.ui.parseCaptions
import org.junit.Assert.*
import org.junit.Test

class CaptionTest {
    @Test fun orderedStamps() {
        val result = parseCaptions("[ar:sample]\n[00:04.2][00:02.01]표시 시험")
        assertEquals(listOf(2.01, 4.2), result.map { it.time })
        assertTrue(result.all { it.body == "표시 시험" })
    }
    @Test fun plain() {
        assertTrue(parseCaptions("예시 1\n예시 2").all { it.time < 0 })
        assertTrue(parseCaptions("[ar:sample]").isEmpty())
    }
}
