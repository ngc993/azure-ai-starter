class PcmCapture extends AudioWorkletProcessor {
  constructor() {
    super()
    this.phase = 0
    this.samples = []
  }

  process(inputs) {
    const channel = inputs[0]?.[0]
    if (!channel) return true
    for (const sample of channel) {
      this.phase += 24000 / sampleRate
      while (this.phase >= 1) {
        this.phase -= 1
        this.samples.push(Math.max(-1, Math.min(1, sample)))
        if (this.samples.length === 2400) {
          const bytes = new ArrayBuffer(this.samples.length * 2)
          const view = new DataView(bytes)
          this.samples.forEach((value, index) => view.setInt16(index * 2, value < 0 ? value * 32768 : value * 32767, true))
          this.port.postMessage(bytes, [bytes])
          this.samples = []
        }
      }
    }
    return true
  }
}

registerProcessor('pcm-capture', PcmCapture)
